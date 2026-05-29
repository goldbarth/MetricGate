# ADR-004: Counter Strategy — Fixed Window for Quotas, Token Bucket for Rate Limits

**Date:** 2026-05-05  
**Status:** Accepted

---

## Context

The Enforcement service decides whether each incoming API call is permitted, based on two independent classes of constraint:

1. **Plan quota** — long-window allowances such as "10,000 calls per month". The window is large, the count is large, the precision required is "did the tenant exceed its allowance for this billing period?"
2. **Rate limit** — short-window protection such as "100 calls per minute" or "20 calls per second". The window is small, the count is small, and the precision required is sub-window — bursts within the window must be smoothed.

A single counter implementation does not serve both well. Fixed-window counters are simple and accurate enough for monthly quotas but allow burst doubling at window boundaries (a tenant can spend its full allowance in the last second of one window and again in the first second of the next). Token buckets handle bursts gracefully but require more state per tenant and more careful concurrency handling.

Four approaches were considered:

1. **Fixed window everywhere** — `INCR` with TTL aligned to window expiry; simple and atomic
2. **Sliding window log** — record a timestamp for every request; count requests within the window on each check
3. **Sliding window counter** — weighted combination of two adjacent fixed windows; approximates sliding window with constant memory
4. **Token bucket** — capacity and refill rate per tenant; atomic check-and-decrement via Redis Lua

---

## Decision

We use **two strategies side by side**, each applied where it fits:

- **Fixed-window counters** for plan quotas (per-tenant, per-window). The window key encodes the period (`monthly`, `daily`, `hourly`) and its boundary timestamp.
- **Token buckets** for rate limits (per-tenant, configurable capacity and refill rate). Implemented as a Redis Lua script that performs the check-and-decrement atomically.

Both mechanisms are checked on every request. A request passes only if both decisions allow it. The order of checks is fixed: rate limit first, quota second. This ordering minimizes wasted work on bursts that would have been rate-limited regardless.

### Fixed-window counter

```
Key:    quota:counter:{tenantId}:{period}:{windowStart}
Value:  integer (current count)
TTL:    aligned to window end (e.g. month-end + 1 hour grace)
```

On each request (atomic Lua script):

```
current = INCR quota:counter:tenant_42:monthly:2026-05
if current == 1:
    PEXPIRE quota:counter:tenant_42:monthly:2026-05 <ms-until-month-end>
```

The `PEXPIRE` is set only on key creation (`current == 1`). Setting TTL on every increment would reset the window boundary on each request, silently extending the window. The Lua script makes the INCR + conditional PEXPIRE atomic, so no partial-write race can produce a counter without a TTL.

The check is the value comparison after the increment:

```
if returned_count > limit:
    request denied; counter is rolled back via DECR
```

### Token bucket

```
Key:   ratelimit:bucket:{tenantId}
Value: { tokens: <float>, last_refill: <unix_timestamp> }
TTL:   1 hour idle (refreshed on each access)
```

The Lua script performs:

1. Read current bucket state (defaulting to full capacity if absent)
2. Compute elapsed time since `last_refill`
3. Add `elapsed × refill_rate` tokens, capped at capacity
4. If `tokens >= 1`, decrement by 1 and return ALLOW
5. Otherwise return DENY
6. Write updated bucket state

The script runs as a single atomic operation, eliminating the read-modify-write race that a non-atomic implementation would have under concurrent requests for the same tenant.

### Rollback semantics

When a quota check fails after a rate-limit check passed (or vice versa, though that is the quota-first order, which we do not use), the already-mutated state must be rolled back. For the fixed-window counter, this is `DECR`. For the token bucket, no rollback is performed: the consumed token represents work the system did to evaluate the request, and over a small number of denied requests this drift is negligible. The token bucket recovers naturally through refill.

This asymmetry is intentional — fixed-window counter rollback is cheap and correct; token bucket rollback would require a second Lua script and additional state, with no observable benefit for the operator.

---

## Consequences

### Benefits

- **Each strategy is used where its semantics fit.** Fixed-window counters are correct enough for billing (the operator cares about monthly totals, not millisecond-precision smoothing). Token buckets handle bursts as expected by API consumers (a one-second pause refills capacity for the next call). Forcing one mechanism on both problems would compromise one of them.

- **Both mechanisms are atomic in Redis.** The fixed-window `INCR` is single-command atomic by definition. The token bucket Lua script is atomic by Redis's single-threaded execution model. Neither requires distributed locking, and neither has a correctness bug under concurrent access from multiple Enforcement instances.

- **The hot path is two Redis round-trips.** One `EVAL` for the token bucket script, one `INCR` for the quota counter. Both are sub-millisecond on local Redis. The latency budget is comfortably met. Measured end-to-end on AMD Ryzen 7 5800X / .NET 10 / Redis 7 (Docker, localhost): **p50 = 102 µs, p95 = 109 µs** at single-request concurrency — 91× below the 10 ms target. At 50 concurrent requests, per-request latency drops to **p50 = 4 µs** via StackExchange.Redis connection multiplexing. Full results in [docs/benchmarks.md](../benchmarks.md).

- **Bucket capacity and refill rate are independent of quota limits.** A tenant on a 10k-monthly plan can have its rate limit configured at 100/min or 1000/min based on the deployment context, without changing the quota model. The two dimensions are decoupled at the configuration layer.

### Trade-offs

- **Fixed-window quotas allow boundary bursts.** A tenant can issue its full monthly allowance in the last hour of one month and again in the first hour of the next. For monthly billing this is acceptable — the operator counts calls per billing period, and the boundary case is rare. For shorter quota windows (hourly, daily) it could matter; the mitigation is to use the rate limit (token bucket) to smooth bursts that would otherwise concentrate at boundaries.

- **Two checks per request, not one.** Every request hits both Redis keys. Coalescing them into a single Lua script is possible but ties the two mechanisms together at the implementation level, making either one harder to evolve. The clarity of two independent checks was chosen over the marginal latency improvement of coalescing.

- **The token bucket Lua script must be maintained.** Lua scripts are versioned by hash and reloaded on Redis restart. The script is small (~20 lines) but represents code outside the .NET solution. Tests must cover the script directly using a Redis Testcontainer; relying on .NET-side mocks would miss script-level bugs.

- **Token consumption on denied requests is unrecoverable.** A denied request still consumes the token's worth of "evaluation". Under high deny rates this drift could be visible in operator dashboards as "tokens consumed but no requests passed". The drift is bounded by the burst capacity and self-corrects through refill, so it does not accumulate indefinitely.

- **No sliding-window quota option.** Tenants on the platform get fixed-window quotas only. If a future plan structure requires smoother quota enforcement (e.g. "rolling 30-day window"), the model would need a sliding window counter for that subset of plans. The decision to defer this is made on the basis that no current plan requires it.

### When to revisit

- If boundary bursts on fixed-window quotas cause customer disputes (a tenant exceeds its monthly plan in a 24-hour window straddling a boundary), introducing a sliding window counter for the affected period type is the targeted fix. The fixed-window implementation does not need to be removed; both can coexist on a per-plan basis.
- If token bucket Lua scripts become a maintenance burden, libraries like `RedisRateLimiting` or `BucketRateLimiter` for .NET could replace the in-house script. This is a code-organization change, not an architectural one, and should be deferred until the maintenance burden materializes.
- If quota enforcement needs to span multiple Redis instances (e.g. a multi-region deployment), the current single-Redis assumption breaks. Cross-region quota coordination is a substantial architectural change and is explicitly out of scope; the model assumes one logical Redis for the deployment.
