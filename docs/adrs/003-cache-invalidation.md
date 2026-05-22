# ADR-003: Cache Invalidation Strategy — TTL, Pub/Sub Eviction, and Tag-Based Cascades

**Date:** 2026-05-05  
**Status:** Accepted

---

## Context

MetricGate's hot path resolves API key authentication, tenant identity, plan limits, and tenant hierarchy on every check. Without caching, each check would require database reads against the Plans service over an HTTP call from Enforcement. The latency budget for the check API (sub-10 ms p95) does not permit this.

Redis serves as the cache layer. Multiple cache entries depend on the same upstream state, and a single domain event can invalidate many entries at once. Three invalidation strategies were considered, each addressing a different invalidation scenario:

1. **TTL-only** — every cache entry has an expiry; staleness is bounded by the TTL window
2. **Pub/Sub eviction** — Plans publishes change events; Enforcement subscribes and deletes affected keys directly
3. **Tag-based cascades** — cache entries are grouped by logical tags; an invalidation event evicts all entries sharing a tag

Domain events that trigger invalidation:

| Event | Affected entries |
|---|---|
| `ApiKeyRevoked` | One plan resolution entry |
| `ApiKeyRotated` | Two plan resolution entries (old + new key, with grace period) |
| `PlanUpdated` | All plan resolution entries holding that plan |
| `TenantHierarchyChanged` | Plan resolutions, hierarchy chains, and authorization decisions across the affected subtree |
| `TenantTypeChanged` | Hierarchy chains, plan resolutions, authorization decisions for the affected tenant and descendants |

The first two events affect a small, identifiable set of keys. The last three can affect arbitrarily many entries within a bounded subtree.

---

## Decision

We use **all three strategies in combination**, each applied to the scenario it fits:

| Scenario | Primary mechanism | Backup |
|---|---|---|
| Single-key invalidation (key revoke, single plan resolution) | Pub/Sub eviction | TTL |
| Plan-update cascade (one plan, many resolutions) | Tag-based eviction by plan ID | TTL |
| Hierarchy cascade ([ADR-001](001-tenant-hierarchy.md)) | Tag-based eviction by subtree root ID | TTL |
| Counter and rate-limit state | TTL only (no event-driven eviction needed) | — |

Every cache entry has a TTL regardless of which other mechanism applies. TTL is the safety net that ensures eventual consistency even if a Pub/Sub message is lost or a tag membership is incorrectly maintained.

### Tag implementation

Tags are stored as Redis Sets. When an entry is written, its key is added to one or more tag sets. On invalidation, all keys in the tag set are read, deleted, and the tag set itself is cleared.

```
SET    plan:resolution:hash_abc123                    → { tenant, plan, limits }
EXPIRE plan:resolution:hash_abc123                    3600
SADD   tag:plan:plan_42                               plan:resolution:hash_abc123
SADD   tag:tenant:tenant_root_99                      plan:resolution:hash_abc123
```

On `PlanUpdated(planId=42)`:

```
SMEMBERS tag:plan:plan_42                            → [plan:resolution:hash_abc123, ...]
DEL      plan:resolution:hash_abc123 plan:resolution:hash_def456 ...
DEL      tag:plan:plan_42
```

Tag set entries are not authoritative. A key may exist in a tag set after expiring; this is harmless because the `DEL` on a non-existent key is a no-op. A key may have expired from the tag set but still exist as a value (if the tag TTL was shorter than the value TTL); this is prevented by setting tag TTLs longer than any tagged value's TTL and re-adding tags on each value write.

### Pub/Sub channel layout

Plans publishes domain events to a single Redis Pub/Sub channel `metricgate:invalidations` with a JSON payload identifying the event type and affected IDs:

```json
{ "eventType": "PlanUpdated", "payload": "{\"planId\": \"plan_42\"}" }
{ "eventType": "TenantHierarchyChanged", "payload": "{\"tenantId\": \"tenant_root_99\"}" }
{ "eventType": "ApiKeyRevoked", "payload": "{\"apiKeyHash\": \"hash_abc123\"}" }
```

Enforcement subscribes to this channel and routes each event to its handler. A missed message is recovered through TTL expiry of the affected entries; this is the bounded staleness contract.

### TTL values

| Entry type | TTL |
|---|---|
| Plan resolution | 5 minutes |
| Tenant hierarchy chain | 1 hour |
| Subtree membership set | 1 hour |
| Authorization decision (where cached) | 1 minute |
| Tag sets | 2 hours (always exceeds any tagged value's TTL) |
| Quota counters | aligned to window expiry (variable) |
| Rate-limit buckets | 5 minutes idle (refreshed on use) |

Plan resolution has a deliberately short TTL because it is the highest-frequency lookup and the highest-cost staleness — a stale entry can authorize a request that should have been denied.

---

## Consequences

### Benefits

- **Each scenario uses the cheapest mechanism that fits.** Single-key invalidations do not pay the cost of tag-set lookups; cascades do not require enumeration of all possible affected keys ahead of time. The system avoids the trap of forcing one mechanism to do everything.

- **TTL as backstop guarantees eventual consistency without operational discipline.** Pub/Sub messages can be lost. Tag sets can be corrupted by partial writes. Both failures self-heal at the next TTL expiry. There is no class of cache inconsistency that requires manual intervention.

- **Tag membership is explicit and auditable.** A debugging operator can inspect `SMEMBERS tag:plan:plan_42` to see exactly which entries will be evicted on a plan update. Compare to alternatives like Redis keyspace notifications or pattern-based deletion (`KEYS plan:resolution:*`), which are either non-deterministic or operationally dangerous on production-sized caches.

- **The hierarchy cascade is bounded by the subtree, not by the whole keyspace.** A `TenantHierarchyChanged` event for a small reseller's subtree evicts only that reseller's entries. The cost of invalidation scales with subtree size, not total cache size. This matters because hierarchy changes are infrequent but can affect many entries when they happen.

### Trade-offs

- **Pub/Sub is fire-and-forget.** Redis Pub/Sub does not persist messages. A subscriber that disconnects momentarily will miss any messages published during the disconnect window. The TTL backstop covers this, but the staleness window during a subscriber outage is the maximum TTL of affected entries (5 minutes for plan resolutions, 1 hour for hierarchy entries). Operators must accept this bound; the alternative is Redis Streams with consumer groups, which adds operational complexity disproportionate to the gain at this scale.

- **Tag sets must be maintained on every write.** Forgetting to add a tag membership when a value is written produces silent staleness — the value will not be evicted by a tag-based invalidation and will only expire via TTL. This is a class of bug that integration tests must specifically catch. The alternative (deriving tag membership from key naming patterns) is fragile in a different way and was rejected.

- **Tag eviction is not atomic with respect to writes.** Between `SMEMBERS` and `DEL`, new entries can be written that match the same tag. These new entries will not be evicted by the in-flight invalidation and will only expire via TTL. For plan updates this is acceptable because the new entries already reflect the updated plan. For hierarchy changes it is also acceptable because the cascade is followed by a fresh resolution that observes the new state.

- **TTL values are guesses until measured.** The chosen values reflect intuition about read frequency vs. staleness cost. They are not derived from production traffic patterns because there are none. The values are listed as configuration so they can be revised once benchmark data exists.

### When to revisit

- If subscriber outages become frequent enough that the TTL backstop is the primary consistency mechanism in practice, replacing Pub/Sub with Redis Streams (and tracking consumer offsets) becomes worthwhile. The trigger is operational frequency, not theoretical desirability.
- If tag set maintenance is a recurring source of bugs in code review, an aspect-oriented or middleware-based approach (e.g. cache decorators that derive tags from request context) could centralize the responsibility. This is a code organization change, not an architectural one.
- If real-time invalidation guarantees become a requirement (e.g. revoked API keys must not authorize a single request after revocation), the model needs synchronous coordination — likely a write-through cache or a distributed lock around critical operations. This would be a significant change and should be treated as a new decision.
