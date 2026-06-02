# ADR-006: Service Communication — Synchronous HTTP and Asynchronous Kafka

**Date:** 2026-06-02
**Status:** Accepted

---

## Context

MetricGate is three independently deployable services (Plans, Enforcement, Usage), each with its own PostgreSQL database. They must exchange data without sharing storage. Two distinct interaction shapes exist:

1. **Read-on-demand** — Enforcement's hot-path check API (`is this API key allowed?`) needs an authoritative plan resolution when its cache has no answer. This is a request/response interaction with a hard latency budget (sub-10 ms p95 for the check, [ADR-003](003-cache-invalidation.md)).
2. **State propagation** — when Plans mutates tenant hierarchy, plan definitions, or assignments, both Enforcement and Usage must eventually learn about it. When Enforcement authorizes a request, Usage must eventually record it. These are fire-and-forget notifications with no caller waiting on a result.

The two shapes have opposite requirements. Read-on-demand needs a synchronous answer now; the caller cannot proceed without it. State propagation needs durability and ordering but tolerates latency — a few seconds of staleness is acceptable because the cache TTL backstop ([ADR-003](003-cache-invalidation.md)) bounds it anyway.

Forcing both onto one transport is the trap to avoid. A purely synchronous mesh couples every service's availability to every other's. A purely asynchronous mesh cannot answer a cold cache miss without a request/response round-trip the check path has no time for.

---

## Decision

We use **synchronous HTTP for the single read-on-demand edge, and asynchronous Kafka for all state propagation.**

### Communication edges

| Edge | Transport | Trigger | Synchronous? |
|---|---|---|---|
| Enforcement → Plans | HTTP (REST) | Cache miss / stale-entry refresh only | Yes |
| Plans → Enforcement | Kafka `plans.changes` | Hierarchy / plan / assignment change | No |
| Plans → Usage | Kafka `plans.changes` | Hierarchy / plan / assignment change | No |
| Enforcement → Usage | Kafka `usage.events` | Authorized request recorded | No |

Topic design, partitioning, and ordering guarantees for the Kafka edges are specified in [ADR-007](007-kafka-topic-design.md). The Kafka→Redis invalidation bridge that fans `plans.changes` out to Enforcement instances is described in [ADR-003](003-cache-invalidation.md).

### Why Plans is the only synchronous dependency

Plans is the **system of record** for tenant identity, plan limits, and hierarchy. On a cold cache miss, Enforcement has no local data to authorize against and no safe default — denying every request during a cache miss would make the service useless, and allowing them would breach the tenant isolation and quota contract. It must obtain the authoritative resolution from Plans, and it must obtain it within the check's latency budget. That is an inherently synchronous interaction.

Every other cross-service need is a *notification*, not a *query*:

- Enforcement does not block on Plans for invalidation — it consumes `plans.changes` and evicts asynchronously. A delayed event only widens the staleness window, which TTL already bounds.
- Usage never blocks anyone. It is an append-only consumer of both topics; nothing waits on its write.
- Plans never calls another service synchronously. It owns its data and publishes changes through its outbox; it has no Redis or HTTP dependency on Enforcement or Usage.

So exactly one edge is request/response because exactly one interaction cannot tolerate eventual consistency. Keeping the synchronous surface to a single edge minimizes the availability coupling between services: only Enforcement's cold-miss path depends on Plans being reachable, and even that path degrades rather than fails (see below).

### HTTP edge details

- Enforcement calls Plans **only on a cache miss or stale-entry refresh**, never on a cache hit. Under steady state with a warm cache the HTTP edge is nearly idle; it is the exception path, not the hot path.
- The client is configured with a timeout, a single retry, and a circuit breaker (`Enforcement.Infrastructure.DependencyInjection`) so a slow or flapping Plans instance cannot stall the check path indefinitely.
- The resolution returned is then cached per [ADR-003](003-cache-invalidation.md), so a given key pays the synchronous cost at most once per TTL window.

---

## Degradation strategy

A dependency outage degrades the affected path; it does not take the service down. The full matrix and its test coverage live in [failure-modes.md](../failure-modes.md); the communication-relevant cases:

| Dependency down | Effect on communication | Behavior |
|---|---|---|
| Plans (HTTP) | Cold-miss resolution unavailable | Serve stale cache and extend its TTL; cold miss with no entry denies (`unknown_key`). `/health` `plans` → Degraded. |
| Kafka | State propagation stalls | Enforcement buffers `usage.events` in its outbox and drains on recovery; `plans.changes` consumption resumes from the committed offset. Staleness bounded by TTL. |
| Redis | Cache + invalidation fan-out unavailable | Enforcement bypasses the cache and resolves directly from Plans over HTTP (uncached). `/health` `redis` → Degraded. |

The design point: the synchronous edge has a fallback (stale cache), and the asynchronous edges have durability (Kafka log + outbox). No single outage produces a hard failure, and no outage produces silent incorrectness — a cold miss against an unreachable Plans denies rather than guesses.

---

## Consequences

### Benefits

- **Availability coupling is minimized to one edge.** Only Enforcement's cold-miss path depends on Plans being up, and it degrades to stale cache rather than failing. Plans and Usage have no synchronous dependency on anyone, so they can be deployed, restarted, or scaled without coordinating with the others.

- **The hot path is asynchronous in steady state.** With a warm cache, a check involves no cross-service call at all — the synchronous HTTP edge is exercised only on a miss. The latency budget is met by Redis, not by Plans.

- **Each transport carries the traffic it suits.** Request/response semantics for the one interaction that needs an answer now; a durable, ordered log for notifications that must arrive but can arrive late. Neither is bent to do the other's job.

- **Ordering and durability where it matters.** Kafka with a `tenantId` partition key ([ADR-007](007-kafka-topic-design.md)) guarantees per-tenant ordering end-to-end, and the outbox guarantees no usage event is lost across a Kafka outage. The synchronous edge needs neither, so it pays for neither.

### Trade-offs

- **The HTTP edge is a runtime dependency, not just a build-time one.** Even though it is the exception path, a Plans outage that coincides with a cold cache (e.g. just after an Enforcement deploy with an empty cache) produces denials for un-cached keys until Plans recovers. The stale-cache fallback does not help a key that was never resolved. This is accepted: a cold-start window with a dependency down is a narrow, observable, and self-healing condition, not a correctness violation.

- **Two transports mean two failure surfaces and two sets of operational knowledge.** Operators must understand both HTTP resilience (timeout/retry/circuit breaker) and Kafka consumer lag / outbox drain. The runbook ([#59](../metricgate-issues.md)) documents both. The alternative — one transport — trades this for worse coupling, which is the larger cost.

- **Eventual consistency is visible to clients.** A plan change made in Plans is not instantly enforced; it propagates through `plans.changes` and cache invalidation with a bounded delay. This is a deliberate property of the system ([ADR-003](003-cache-invalidation.md)), not an accident of the communication design, but it is worth stating that the asynchronous edges are *why* the system is eventually consistent rather than strongly consistent.

### When to revisit

- If a second interaction genuinely cannot tolerate eventual consistency (e.g. a requirement that a revoked key be denied within a single request, not within a TTL window), that introduces a new synchronous edge and should be treated as a new decision — synchronous coordination, not a tweak to this one. See the corresponding note in [ADR-003](003-cache-invalidation.md).
- If the HTTP edge's cold-miss volume grows enough that direct Plans calls threaten the latency budget under cache churn, the answer is cache warming or a read replica of Plans data, not removing the synchronous edge.
- If service-to-service calls multiply beyond the single Plans edge, the authentication model for those calls (ADR-009, planned in [#58](../metricgate-issues.md)) and a service mesh become worth evaluating. At a single synchronous edge, neither is justified.
