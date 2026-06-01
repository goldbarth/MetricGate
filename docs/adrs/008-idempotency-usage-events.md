# ADR-008: Idempotency for Usage Events

**Date:** 2026-06-01  
**Status:** Accepted

---

## Context

The Usage service persists every enforcement decision by consuming the
`usage.events` Kafka topic (produced by Enforcement) into the partitioned
`UsageEvents` table. Those rows are the source of truth for the usage aggregates
that feed billing and reporting.

Kafka delivery is **at-least-once**, not exactly-once. The same event can reach
the consumer more than once in normal operation:

- The consumer commits offsets only after a successful DB write. If it crashes
  *between* the write and the offset commit, the event is redelivered on restart.
- A consumer-group rebalance revokes partitions whose in-flight messages were not
  yet committed; the new owner re-reads them.
- A `Seek`-based retry (used by the `plans.changes` consumer) deliberately
  re-reads the same offset after a transient failure.

If duplicates were persisted, every aggregate computed from `UsageEvents` would
overcount, directly corrupting billing-relevant numbers. The consumer therefore
needs persistence that is **idempotent**: processing the same event twice must
leave exactly one row.

Two questions need explicit decisions: what identity defines "the same event",
and how the duplicate is rejected at write time.

---

## Decision

### Producer-assigned `EventId`

Enforcement stamps a fresh `EventId` (a `Guid`) on each `UsageEvent` when it is
created, before it is written to the Enforcement outbox (see ADR-007 and the
producer-contract work). Because the outbox stores the fully serialized event,
a redelivery transmits the **identical** `EventId` — the identity is stable
across retries, not regenerated. `EventId` is the idempotency key.

This is a domain identity assigned once at the point of truth, not derived from
message content. A content hash was rejected: two genuinely distinct decisions
for the same key at the same sub-second instant would hash equal and one would be
silently dropped — unacceptable for billing data.

### Idempotent write via `ON CONFLICT DO NOTHING`

The `UsageEvents` table carries a unique index on `(EventId, Timestamp)`. The
consumer's persistence handler inserts with:

```sql
INSERT INTO "UsageEvents" (...) VALUES (...)
ON CONFLICT ("EventId", "Timestamp") DO NOTHING
```

A first insert writes one row; a redelivery conflicts on the unique index and
affects zero rows. The handler inspects the affected-row count and logs a
duplicate at **info**, not error — a duplicate is expected, not a fault.

The unique index includes `Timestamp` because `UsageEvents` is partitioned by
month on `Timestamp` (ADR for monthly partitioning), and PostgreSQL requires the
partition key in every unique constraint on a partitioned table. This is sound
because an event's `Timestamp` is fixed at production time: the same `EventId`
always carries the same `Timestamp`, so `(EventId, Timestamp)` identifies the
event as precisely as `EventId` alone would.

The conflict check is the *only* dedup step — there is no separate "does this
EventId already exist?" query before the insert. A single round-trip carries the
whole cost, and the check is atomic with the write, so concurrent consumers
cannot both insert the same event.

### The 24-hour window

The "24-hour dedup window" referenced in the milestone is a statement about the
**redelivery horizon**, not a configured cutoff. Redeliveries in this system are
caused by offset-commit gaps, rebalances, and restarts — all bounded by minutes,
not days. Twenty-four hours is the conservative upper bound on how long a
duplicate can plausibly lag the original, given normal operational events
(deploys, node restarts, short outages).

The implementation does **not** narrow dedup to 24 hours. The unique index
rejects a duplicate for as long as the partition containing the original row
remains attached — i.e. across the table's full retention, which is far longer
than a day. The 24-hour figure is therefore a *lower bound* on guaranteed dedup
completeness: any redelivery within a day is certainly caught, and in practice so
is any redelivery within the retention window. We do not rely on a time-bounded
lookup, so there is no window to tune or to get wrong.

---

## Consequences

### Benefits

- **Exactly-once *effect* on at-least-once delivery.** A crash between the DB
  write and the offset commit redelivers the event; the re-insert no-ops; the
  aggregate count is correct. The system gets the billing guarantee it needs
  without the cost and fragility of exactly-once Kafka semantics.

- **Dedup is atomic and concurrency-safe.** Because rejection happens in the
  insert via the unique index, two consumers (or a consumer and a retry)
  processing the same event cannot both succeed. No application-level locking or
  pre-read is required.

- **No read-before-write overhead.** A single `INSERT ... ON CONFLICT` carries
  the dedup; throughput on the hot ingest path is unaffected by the guarantee.

- **Duplicates are observable, not alarming.** They are logged at info with the
  `EventId`, so redelivery rate is visible without polluting error budgets.

### Trade-offs

- **Index storage cost.** The unique `(EventId, Timestamp)` index grows with the
  number of events and is duplicated per monthly partition. This is the price of
  authoritative dedup; it is proportional to the data and acceptable at this
  scale. Detaching old partitions for archival also drops their indexes,
  bounding total index size.

- **Dedup completeness ends at partition detachment.** Once a month's partition
  is detached/archived, a (pathologically late) redelivery of an event from that
  month would no longer find a conflicting row. Such a redelivery would also fall
  outside any attached partition's range and fail to route, so it cannot silently
  double-count. Because detachment happens months after the redelivery horizon,
  this is a non-issue operationally, but it is the formal limit of the guarantee.

- **Correctness depends on the producer.** Dedup is only as good as `EventId`
  stability. If Enforcement ever regenerated `EventId` on a resend instead of
  replaying the stored event, duplicates would slip through. The outbox design
  (store-then-publish the serialized event) preserves this invariant; any change
  to the producer must keep it.

- **`PlanId` and `DenyReason` are not persisted.** The `UsageEvents` entity omits
  them by design, so they play no part in identity or dedup. Noted here only to
  make the identity surface explicit.

### When to revisit

- If index storage on `(EventId, Timestamp)` becomes significant, consider a
  hash index on `EventId` within each partition, or a shorter retention before
  archival.
- If a future source can legitimately redeliver events months late (e.g. a
  replay/backfill tool), add an explicit replay path that targets the correct
  partition rather than relying on the live ingest dedup.
- If exactly-once Kafka semantics are adopted elsewhere, re-evaluate whether the
  application-level idempotent write is still required (it almost certainly
  remains the cheaper and more portable guarantee).
