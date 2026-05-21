# ADR-007: Kafka Topic Design and Partitioning

**Date:** 2026-05-21
**Status:** Accepted

---

## Context

MetricGate uses Kafka (via Redpanda) for asynchronous communication between services. Two topics are required:

- `plans.changes` — emitted by the Plans service; consumed by Enforcement and Usage
- `usage.events` — emitted by the Enforcement service; consumed by the Usage service

Three questions require explicit decisions: partition count, partition key choice, and retention strategy.

---

## Decision

### Topics

| Topic | Partitions | Replicas | Retention |
|---|---|---|---|
| `plans.changes` | 6 | 1 (dev) / 3 (prod) | 7 days |
| `usage.events` | 6 | 1 (dev) / 3 (prod) | 7 days |

### Partition key: `tenantId`

All messages in both topics use `tenantId` (as a string) as the Kafka partition key.

This guarantees that all events for a given tenant are routed to the same partition and therefore delivered in creation order to a single consumer instance. Enforcement and Usage both depend on ordered delivery for correctness: a `PlanUpdated` event must be processed before the next `PlanAssigned` for the same tenant; a `TenantHierarchyChanged` event must be applied before subsequent hierarchy reads.

Alternatives considered:
- **No key (round-robin)** — maximises throughput but loses ordering guarantees; unsafe for hierarchy and plan state.
- **`apiKeyId` key** — ordering within a key would be finer-grained than needed; tenant-level order is sufficient.
- **Event type as key** — would group all events of the same type together rather than by tenant; wrong semantic.

### Consumer group strategy

| Consumer | Group ID | Topic |
|---|---|---|
| Enforcement cache invalidation | `enforcement-plans` | `plans.changes` |
| Usage hierarchy read model | `usage-plans` | `plans.changes` |
| Usage event persistence | `usage-events` | `usage.events` |

Each consumer group maintains its own offset cursor. Multiple consumer groups on the same topic do not interfere with each other.

### Schema versioning

All event payloads carry an `EventVersion` string field (current value `"1"`). Consumers must check `EventVersion` before deserializing the payload body. Version increments follow these rules:

- **Additive field addition** — allowed without version bump; consumers must tolerate unknown fields.
- **Field removal or rename** — requires version bump to `"2"`; old consumers continue reading `"1"` until drained.
- **Semantic change to existing field** — requires version bump regardless of structural compatibility.

The `EventVersion` field is the first property serialized. Consumers may deserialize only this field before deciding how to handle the message.

---

## Consequences

### Benefits

- **Tenant-level ordering is guaranteed end-to-end.** From outbox insert through Kafka delivery to consumer processing, events for the same tenant are always ordered. This is the invariant that Enforcement and Usage depend on for cache coherence and aggregate correctness.

- **Partition count supports horizontal scaling.** Six partitions per topic allow up to six parallel consumer instances per consumer group before repartitioning is needed. At MetricGate's initial scale this is well above the concurrency requirement, and the number can be increased non-destructively.

- **Consumer groups are independent.** Enforcement and Usage consume `plans.changes` at their own pace. A slow Usage consumer does not affect Enforcement cache invalidation latency.

- **Explicit versioning prevents silent deserialization failures.** A consumer that receives a `"2"` message it does not understand can dead-letter or skip it rather than silently misinterpreting the payload.

### Trade-offs

- **Hot-partition risk on skewed tenant distributions.** If one tenant generates significantly more events than others (a large reseller with many sub-tenants being reorganized), all its events land on one partition. This is acceptable because Plans writes are infrequent and even a busy reseller will not saturate a single partition at this scale.

- **Replica count is 1 in development.** A single-node Redpanda instance cannot replicate across brokers. Production deployments must override this configuration. The `|| true` in the init command allows the topic-create to succeed idempotently if topics already exist with a different replica count.

- **Retention of 7 days is a default, not a business requirement.** If consumers are expected to be offline for longer (cold-start scenarios, extended maintenance), retention must be increased. The correct value depends on the maximum acceptable lag before a consumer must be rebuilt from a snapshot rather than replaying from the log.

### When to revisit

- If partition count becomes a bottleneck (consumer lag grows under normal load), increase partitions and manually reassign existing partitions to consumers. This is a Kafka admin operation and does not require code changes.
- If usage patterns require per-event-type queues (e.g. high-frequency `usage.events` needs different retention than low-frequency `plans.changes`), topics can be split further without changing the partition key strategy.
- If strong schema evolution guarantees are required beyond field addition, adopt Avro with a schema registry. The current JSON approach is sufficient for the number of event types and consumers at this scale.
