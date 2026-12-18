# Runbook

Operational procedures for MetricGate. Every command, endpoint, key, and topic below is the
real one used by the running services — copy-paste ready against a local `docker compose` stack
(adjust hosts/ports for production).

See also: [failure-modes.md](failure-modes.md) (how each dependency outage degrades),
[observability.md](observability.md) (tracing), [ADR-003](adrs/003-cache-invalidation.md)
(cache/invalidation), [ADR-006](adrs/006-service-communication.md) (service communication).

---

## Quick reference

Host API ports below are the `docker-compose` defaults (`.env.example`: `PLANS_API_PORT=5000`,
`ENFORCEMENT_API_PORT=5001`, `USAGE_API_PORT=5002`); containers listen on `8080` internally.

| Service | Host port | Main endpoints | Postgres (host port) | Health checks |
|---|---|---|---|---|
| Plans | `5000` | `GET /health`, `GET /internal/resolve/{keyHash}` | `5432` (`metricgate-postgres-plans`) | `database` |
| Enforcement | `5001` | `GET /health`, `POST /check` | `5433` (`metricgate-postgres-enforcement`) | `database`, `redis`, `plans` |
| Usage | `5002` | `GET /health`, `GET /api/reports/usage/{tenantId}` | `5434` (`metricgate-postgres-usage`) | `database`, `kafka-consumer` |

| Infra | Where | Notes |
|---|---|---|
| Redis | `localhost:${REDIS_PORT}` (default `6379`) | cache + `metricgate:invalidations` pub/sub |
| Redpanda (Kafka) | `localhost:9092`, admin `9644` | console: `metricgate-redpanda-console` |
| Jaeger UI | `http://localhost:16686` | traces, service `enforcement` |

**Keycloak clients** (realm `metricgate`, seeded from `infra/keycloak/realm-export.json`; dev-only secrets)

| Client | Used by | Dev secret | Redirect / post-logout URIs |
|---|---|---|---|
| `metricgate-admin` | BFF (`https://localhost:7003`) | `metricgate-admin-secret` | `/signin-oidc`, `/signout-callback-oidc` |
| `metricgate-web` | Rails, compose service `web-rails` (`https://localhost:7004`) | `metricgate-web-secret` | `https://localhost:7004/auth/openid_connect/callback`, `https://localhost:7004/` |

`metricgate-web` allows only the Authorization Code flow with PKCE `S256` (no implicit flow, no
direct access grants, no service account) and only the exact URIs above. Tokens carry the realm
roles (`realm_access.roles`) and `tenant_id` from the user attribute `tenantId`, like
`metricgate-admin`.

**Redis keys**

| Key | Holds | Owner |
|---|---|---|
| `plan:resolution:{apiKeyHash}` | tenant + effective plan limits | `RedisKeyResolutionService` |
| `tag:plan:{planId}` | set of resolution keys for a plan | tag set ([ADR-003](adrs/003-cache-invalidation.md)) |
| `tag:tenant:{tenantId}` | set of keys for a tenant subtree | tag set |
| `tenant:hierarchy:{tenantId}` | ancestor chain | `RedisTenantHierarchyCache` |
| `tenant:subtree:{tenantId}` | subtree membership | `RedisTenantHierarchyCache` |
| `ratelimit:bucket:{tenantId}` | token bucket | `RedisRateLimiter` |
| `quota:counter:{tenantId}:{period}:{windowSegment}` | quota counter | `RedisQuotaCounter` |

**Kafka topics / consumer groups**

| Topic | Producer | Consumer group |
|---|---|---|
| `plans.changes` | Plans (outbox) | `enforcement-plans-changes`, `usage-plans-changes` |
| `usage.events` | Enforcement (outbox) | `usage-service` |

Pub/sub channel `metricgate:invalidations` fans `plans.changes` out to all Enforcement instances
via `PlansChangesInvalidationBridge` → `InvalidationSubscriber` ([ADR-003](adrs/003-cache-invalidation.md)).

---

## Demo Notes

### Suggested demo flow

1. `cp .env.example .env && docker compose up -d --build` — builds and starts the full stack (3 services +
   PostgreSQL ×3, Redis, Keycloak, Redpanda, Jaeger). Wait for `docker compose ps` to report all
   services healthy before continuing.
2. Open the API references: Plans `http://localhost:5000/scalar`, Enforcement
   `http://localhost:5001/scalar`, Usage `http://localhost:5002/scalar`.
3. **Get a bearer token.** Every Plans, Enforcement, and Usage endpoint requires authentication —
   without a token each call returns `401` with an empty body. Tokens come from the seeded Keycloak
   realm `metricgate`.

   > **Issuer trap — read this first.** The services validate the token issuer against
   > `http://keycloak:8080/realms/metricgate` (the in-network hostname). If you request the token via
   > `localhost:8080`, Keycloak stamps the issuer as `http://localhost:8080/...`, the services reject
   > it with `401 invalid_token … issuer is invalid`, and the empty body surfaces as a confusing
   > JSON-decode error in your shell. Fix: fetch the token so the issuer reads `keycloak:8080`, either
   > with `curl --resolve` (below) or by adding `127.0.0.1 keycloak` to `/etc/hosts` and using
   > `http://keycloak:8080/...` directly.

   Seeded users (`infra/keycloak/realm-export.json`) — `root-admin` satisfies every policy and is the
   simplest choice for the demo:

   | Username | Password | Role | Can do |
      |---|---|---|---|
   | `root-admin` | `root_admin_secret` | `root-admin` | everything (create tenants, plans, assign, keys) |
   | `reseller-acme` | `reseller_secret` | `reseller-admin` | assign plans + keys within its subtree |
   | `customer-beta` | `customer_secret` | `customer-admin` | read + mint keys within its tenant |

   ```bash
   TOKEN=$(curl -s --resolve keycloak:8080:127.0.0.1 \
     http://keycloak:8080/realms/metricgate/protocol/openid-connect/token \
     -d grant_type=password \
     -d client_id=metricgate-admin \
     -d client_secret=metricgate-admin-secret \
     -d username=root-admin \
     -d password=root_admin_secret \
     | python3 -c 'import sys,json;print(json.load(sys.stdin)["access_token"])')
   echo "len: ${#TOKEN}"   # ~1100+, not 0
   ```

   The token expires after 5 minutes — re-run this if a later call starts returning `401`. In the
   Scalar UI, paste the token under **Authorize** instead of the `curl` header. When debugging, use
   `curl -i` so you see the status code and `WWW-Authenticate` header instead of an opaque empty body.
4. **Create a tenant subtree → a plan → assign it → mint an API key.** `Type` must be one of
   `Root | Reseller | SubReseller | Customer`; `Root` takes no `parentId`. Capture each returned `id`:

   ```bash
   # Root tenant
   ROOT=$(curl -s -X POST http://localhost:5000/api/tenants \
     -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"name":"Acme Root","type":"Root","parentId":null}' \
     | python3 -c 'import sys,json;print(json.load(sys.stdin)["id"])')

   # Customer under the root
   CUST=$(curl -s -X POST http://localhost:5000/api/tenants \
     -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d "{\"name\":\"Beta Customer\",\"type\":\"Customer\",\"parentId\":\"$ROOT\"}" \
     | python3 -c 'import sys,json;print(json.load(sys.stdin)["id"])')

   # Plan (low rate limit so the deny path is easy to trigger in step 5)
   PLAN=$(curl -s -X POST http://localhost:5000/api/plans \
     -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d "{\"ownerTenantId\":\"$ROOT\",\"name\":\"Starter\",\"monthlyQuota\":1000,\"rateLimitCapacity\":10,\"refillRatePerSecond\":1}" \
     | python3 -c 'import sys,json;print(json.load(sys.stdin)["id"])')

   # Assign the plan to the customer
   curl -s -X POST http://localhost:5000/api/tenants/$CUST/plan \
     -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d "{\"planId\":\"$PLAN\"}"

   # Mint an API key — the response field `plaintextKey` is shown ONCE; copy it now
   curl -s -X POST http://localhost:5000/api/tenants/$CUST/api-keys \
     -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"scopes":null,"expiresAt":null}'
   ```
5. Call `POST http://localhost:5001/check` with header `X-Api-Key: <plaintextKey>` → `allow` with the
   resolved plan. Keep calling to exhaust the quota / rate limit → `deny` with reason
   `quota_exceeded` / `rate_limited`.
6. Change the plan's limits in Plans (`PATCH http://localhost:5000/api/plans/$PLAN`) → the next
   `/check` reflects it within the invalidation window (Kafka → Redis), not just at TTL expiry.
7. Open Jaeger `http://localhost:16686` (service `enforcement`): a single trace spans
   `POST /check` → `GET /internal/resolve` (Plans) → `usage.events` publish → Usage `INSERT`.

---

## 1. Investigate stuck enforcement decisions

**Symptom:** `POST /check` keeps returning a stale answer — a revoked key still returns
`{"decision":"allow"}`, or a plan/limit change is not taking effect, or a key denies after a
plan was assigned.

### Step 1 — confirm the current decision

```bash
curl -s -X POST http://localhost:5001/check \
  -H "X-Api-Key: <the-key>" | jq
# allow → { "decision":"allow", "tenantId":"…", "plan":{…} }
# deny  → { "decision":"deny",  "reason":"unknown_key|revoked_key|quota_exceeded|rate_limited" }
```

The `reason` narrows it immediately:
- `unknown_key` — no resolution found (cold miss + Plans unreachable, or key never existed).
- `revoked_key` — resolution says revoked; if the key was *un*-revoked, the cache is stale.
- `quota_exceeded` / `rate_limited` — not a stuck *decision*; see counters in step 4.

### Step 2 — check dependency health

```bash
curl -s http://localhost:5001/health | jq   # enforcement: database, redis, plans
```

If `redis` is Degraded → Enforcement is bypassing the cache (every check hits Plans directly;
slow but correct). If `plans` is Degraded → cold misses deny and stale entries are being served
with extended TTL ([failure-modes.md](failure-modes.md)). Either explains a "stuck" decision.

### Step 3 — inspect the cached resolution

The hash in the key is the same hash Plans resolves on. Look at the entry and its TTL:

```bash
redis-cli GET   "plan:resolution:<apiKeyHash>"
redis-cli TTL   "plan:resolution:<apiKeyHash>"   # seconds remaining; -2 = absent, -1 = no expiry
```

A populated entry with a long TTL that disagrees with Plans means an **invalidation was missed**.

### Step 4 — confirm invalidations are flowing

The Plans → Enforcement path is two hops (Kafka `plans.changes` → Redis `metricgate:invalidations`).
Subscribe live, then make/replay the change in Plans:

```bash
redis-cli SUBSCRIBE metricgate:invalidations
# expect JSON like {"eventType":"ApiKeyRevoked","payload":"{\"apiKeyHash\":\"…\"}"}
```

No message after a Plans change → the bridge or the consumer is stuck. Check Enforcement's
`plans.changes` consumer (section 2) and the startup log line
`Subscribed to Redis channel metricgate:invalidations.`.

### Step 5 — force-evict (remediation)

Once root cause is understood, drop the stale entry; the next check re-resolves from Plans:

```bash
# single key
redis-cli DEL "plan:resolution:<apiKeyHash>"

# everything for one plan (uses the tag set)
redis-cli SMEMBERS "tag:plan:<planId>" | xargs -r redis-cli DEL
redis-cli DEL "tag:plan:<planId>"

# everything for one tenant subtree
redis-cli SMEMBERS "tag:tenant:<tenantId>" | xargs -r redis-cli DEL
redis-cli DEL "tag:tenant:<tenantId>"
```

Force-eviction is a workaround. If invalidations are not flowing, fix the pipeline (section 2) —
the TTL backstop will otherwise mask the problem for one TTL window and it will recur.

---

## 2. Handle Kafka consumer lag

**Symptom:** invalidations or usage aggregation lag behind; `usage-service` or
`enforcement-plans-changes` falls behind the log head.

### Step 1 — measure lag per group

Use `rpk` inside the Redpanda container (it ships there):

```bash
docker exec metricgate-redpanda rpk group list
docker exec metricgate-redpanda rpk group describe enforcement-plans-changes
docker exec metricgate-redpanda rpk group describe usage-plans-changes
docker exec metricgate-redpanda rpk group describe usage-service
```

`rpk group describe` prints per-partition `LAG`. Sustained, growing lag on a partition is the
problem signal; a steady non-zero lag that drains is normal under load.

### Step 2 — locate the bottleneck

- **Lag on `enforcement-plans-changes`** → cache invalidations are delayed. Stale checks are the
  user-visible effect (section 1). The TTL backstop bounds staleness meanwhile.
- **Lag on `usage-service`** → usage events not yet persisted/aggregated. Check Usage health:
  ```bash
  curl -s http://localhost:5002/health | jq   # kafka-consumer goes Degraded if the poll loop is silent >30s
  ```
- **Lag on `usage-plans-changes`** → Usage hierarchy read model is behind.

A dead consumer (process down, crash-looping) shows as no offset movement and a stale member list
in `rpk group describe`. Restart the owning service and watch lag drain.

### Step 3 — hot partition

Both topics key on `tenantId` ([ADR-007](adrs/007-kafka-topic-design.md)). A single very busy
tenant pins its events to one partition; that partition can lag while others are idle. Confirm via
the uneven per-partition `LAG` in `rpk group describe`. There is no per-tenant fix at runtime;
remediation is capacity (more partitions, planned admin op) or accepting bounded lag for that
tenant.

### Step 4 — Kafka itself is down

Enforcement does **not** block on a Kafka outage: `OutboxUsageEventPublisher` buffers
`usage.events` into the Enforcement `OutboxEntries` table (bounded by `MaxBufferSize`; once full,
new events are dropped with a warning). `UsageEventOutboxWorker` drains on recovery, preserving
per-tenant order ([failure-modes.md](failure-modes.md)). After Kafka recovers, confirm the buffer
drains:

```bash
psql -h localhost -p 5433 -U postgres -d <enforcement-db> \
  -c 'SELECT count(*) FROM "OutboxEntries" WHERE "ProcessedAt" IS NULL;'
# Status: 0=Pending, 1=Processing, 2=Done. Unprocessed (ProcessedAt IS NULL) should trend to 0.
```

---

## 3. Recover from a Redis outage

**Behavior during the outage:** Enforcement degrades — `RedisKeyResolutionService` catches the
`RedisException` and resolves **directly from Plans** (uncached). Cache writes are best-effort.
If Redis *and* Plans are both down, a check returns `unknown_key` (deny) rather than throwing.
The `/health` `redis` check reports Degraded ([failure-modes.md](failure-modes.md)).

### Step 1 — confirm Redis state

```bash
redis-cli PING                                   # PONG when back
curl -s http://localhost:5001/health | jq .status
```

The multiplexer is built with `AbortOnConnectFail=false` (#67), so Enforcement keeps retrying and
**reconnects on its own** when Redis returns — no Enforcement restart is required.

### Step 2 — expect a cold cache

After recovery the keyspace is empty (unless persistence was enabled). The first check per key is
a miss → resolves from Plans → repopulates. This is self-healing but shifts load onto Plans during
warmup. Watch the `plans` health check and Plans latency while the cache refills:

```bash
redis-cli DBSIZE        # climbs as resolutions/counters repopulate
redis-cli --scan --pattern 'plan:resolution:*' | head
```

### Step 3 — counters and rate-limit state

`quota:counter:*` and `ratelimit:bucket:*` live only in Redis and are **lost** on a flush/restart
without persistence. Consequence: quota windows and token buckets reset. Quotas are reconstructed
on next use; a reset bucket simply grants a fresh allowance. No manual action — note it in the
incident record since it can briefly let traffic through that a warm bucket would have throttled.

### Step 4 — verify invalidation subscription resumed

`InvalidationSubscriber` re-subscribes on reconnect. Confirm with the live channel and the log line:

```bash
redis-cli SUBSCRIBE metricgate:invalidations   # then trigger a Plans change; expect a message
```

If no messages flow after recovery, restart Enforcement to force a clean re-subscribe.

---

## 4. Handle hierarchy corruption (manual DB intervention)

The Plans service guards every create/move against cycles, depth (`MaxHierarchyDepth = 3`), and
parent-type rules via a recursive-CTE ancestor check, and serializes moves with
`SELECT … FOR UPDATE` ([ADR-001](adrs/001-tenant-hierarchy.md)). Corruption should therefore only
arise from a direct DB write, a restore, or a bug. **Do this on Plans' database (`postgres-plans`,
port `5432`), against the `Tenants` table.**

> **Warning:** This section modifies authoritative tenant data directly, bypassing application
> validation. Take a backup first (`pg_dump`), do it inside a transaction, and verify the cache is
> invalidated afterward (step 4) or Enforcement will serve stale hierarchy decisions.

### Step 1 — detect a cycle

```sql
-- self-parent
SELECT "Id", "ParentId", "Type" FROM "Tenants" WHERE "Id" = "ParentId";

-- a cycle reachable from a starting tenant (recursive walk up the parent chain)
WITH RECURSIVE chain AS (
    SELECT "Id", "ParentId", 1 AS depth, ARRAY["Id"] AS seen
    FROM "Tenants" WHERE "Id" = '<start-tenant-id>'
    UNION ALL
    SELECT t."Id", t."ParentId", c.depth + 1, c.seen || t."Id"
    FROM "Tenants" t
    JOIN chain c ON t."Id" = c."ParentId"
    WHERE t."Id" <> ALL(c.seen)        -- stop if we revisit a node
)
SELECT * FROM chain ORDER BY depth;
```

If the walk stops short of a root or the same `Id` recurs, the chain is broken/cyclic.

### Step 2 — detect orphans and depth violations

```sql
-- orphans: ParentId points at a non-existent tenant
SELECT t."Id", t."ParentId"
FROM "Tenants" t
LEFT JOIN "Tenants" p ON p."Id" = t."ParentId"
WHERE t."ParentId" IS NOT NULL AND p."Id" IS NULL;

-- roots: Root must have no parent (Type is an int enum: 0=Root, 1=Reseller, 2=SubReseller, 3=Customer)
SELECT "Id", "Type", "ParentId" FROM "Tenants" WHERE "Type" = 0 AND "ParentId" IS NOT NULL;
```

### Step 3 — repair (transactional, serialized)

Lock the affected rows the same way the application does, repair, and verify before commit:

```sql
BEGIN;

SELECT "Id", "ParentId" FROM "Tenants"
WHERE "Id" IN ('<child-id>', '<intended-parent-id>')
FOR UPDATE;                                   -- serialize against concurrent moves

-- break the cycle / reattach the orphan
UPDATE "Tenants" SET "ParentId" = '<correct-parent-id>' WHERE "Id" = '<child-id>';

-- re-run the step-1 recursive check here; it must reach a Root within MaxHierarchyDepth (3)
COMMIT;   -- or ROLLBACK if the verification query still shows a problem
```

### Step 4 — invalidate the cache after the fix

The DB write does **not** emit a `plans.changes` event, so Enforcement still holds the old
hierarchy. Manually evict the affected subtree and chains:

```bash
# subtree tag (drops resolutions + decisions tagged for the tenant)
redis-cli SMEMBERS "tag:tenant:<tenantId>" | xargs -r redis-cli DEL
redis-cli DEL "tag:tenant:<tenantId>"

# hierarchy/subtree caches for the touched tenants
redis-cli DEL "tenant:hierarchy:<tenantId>" "tenant:subtree:<tenantId>"
```

Then re-run a `POST /check` for an affected key and confirm the decision reflects the repaired
hierarchy. If many tenants were touched, repeat the eviction per `tenantId`.
