# MetricGate — GitHub Issues & Milestones

## Milestones

| Milestone                         | Description                                                       |
| --------------------------------- | ----------------------------------------------------------------- |
| **M1: Plans Foundation**          | Solution structure, Plans schema, hierarchy, plans, API keys, OIDC |
| **M2: Plans Lifecycle & Events**  | Key rotation, tenant move, outbox, Kafka publishing               |
| **M3: Enforcement & Caching**     | Check API, Redis cache, Pub/Sub invalidation, tag-based eviction  |
| **M4: Counters & Rate Limits**    | Fixed-window counters, token bucket Lua, usage event publishing   |
| **M5: Usage Service**             | Kafka consumer, persistence, aggregation, reports API             |
| **M6: Hardening & Documentation** | Trace propagation, failure tests, edge cases, runbook, README     |

---

## Labels

| Label             | Color   | Description                              |
|-------------------|---------|------------------------------------------|
| `setup`           | #0E8A16 | Project setup & infrastructure           |
| `plans`           | #1D76DB | Plans Service work                       |
| `enforcement`     | #D93F0B | Enforcement Service work                 |
| `usage`           | #5319E7 | Usage Service work                       |
| `api`             | #0366D6 | API endpoints                            |
| `domain`          | #A371F7 | Domain model & entities                  |
| `caching`         | #FBCA04 | Redis caching, invalidation              |
| `messaging`       | #006B75 | Kafka topics, producers, consumers       |
| `auth`            | #B60205 | Authentication & authorization           |
| `observability`   | #FEF2C0 | Logging, tracing, health checks          |
| `testing`         | #0075CA | Unit & integration tests                 |
| `documentation`   | #C5DEF5 | ADRs, README, runbook                    |
| `database`        | #F9D0C4 | Schema, migrations, queries              |
| `reliability`     | #B60205 | Resilience, idempotency, fallback        |

---

## M1: Plans Foundation

### #1 — Initialize solution structure for Plans Service — DONE
**Labels:** `setup`, `plans`

- Create `MetricGate.sln`
- Create `src/Plans` projects: `Plans.Api`, `Plans.Application`, `Plans.Domain`, `Plans.Infrastructure`, `Plans.Contracts`
- Create test projects: `Tests.Plans.Unit`, `Tests.Plans.Integration`, `Tests.Architecture`
- Set up project references following vertical slice convention
- Verify solution builds

**Acceptance criteria:**
- [x] `dotnet build` succeeds
- [x] Plans.Domain has no outbound dependencies
- [x] Plans.Contracts has no dependency on Application or Infrastructure

---

### #2 — Set up Docker Compose with PostgreSQL, Keycloak, Redpanda, Redis, Jaeger — DONE
**Labels:** `setup`

- `docker-compose.yml` with all infrastructure services
- One PostgreSQL instance per service (3 logical databases)
- Keycloak with seed realm for development (root admin, sample reseller, sample customers)
- Redpanda single-node setup for Kafka API
- Redis 7 with no auth in dev mode
- Jaeger all-in-one for trace visualization
- `.env.example` for all required environment variables

**Acceptance criteria:**
- [x] `docker compose up` starts all services
- [x] Keycloak admin UI accessible at configured port
- [x] Redpanda console accessible
- [x] PostgreSQL databases exist for `plans`, `enforcement`, `usage`

---

### #3 — Configure EF Core with PostgreSQL for Plans Service — DONE
**Labels:** `setup`, `plans`, `database`

- Add `PlansDbContext` in `Plans.Infrastructure`
- Configure connection string via environment variable
- Create initial migration (empty)
- Verify migration applies in Docker environment

**Acceptance criteria:**
- [x] `dotnet ef migrations add Initial --project Plans.Infrastructure` succeeds
- [x] Migration applies against Dockerized PostgreSQL

---

### #4 — Define Tenant entity with hierarchy schema — DONE
**Labels:** `plans`, `domain`, `database`

- Create `Tenant` entity (`Id`, `ParentId`, `Type`, `Name`, `CreatedAt`)
- `TenantType` enum: `Root`, `Reseller`, `SubReseller`, `Customer`
- EF Core configuration with `chk_root_has_no_parent` constraint
- Index on `ParentId` for subtree queries
- Migration

**Acceptance criteria:**
- [x] Tenant entity matches scope data model
- [x] Database constraint enforces root/parent consistency
- [x] Index supports efficient hierarchy queries

---

### #5 — Implement TenantHierarchyService with depth and cycle validation
**Labels:** `plans`, `domain`

- Resolve parent chain via recursive CTE
- Validate `MaxHierarchyDepth = 3` on parent assignment
- Detect cycles before persisting
- Validate type consistency (Root has no parent, Customer cannot have Customer parent)
- Throw `DomainException("tenant.depth_exceeded")` and `DomainException("tenant.cycle")` on violations

**Acceptance criteria:**
- [x] Insert at depth 3 succeeds
- [x] Insert at depth 4 throws depth-exceeded exception
- [x] Direct cycle (parent = self) throws cycle exception
- [x] Indirect cycle (parent = grandchild) throws cycle exception
- [x] Unit tests cover each invariant

---

### #6 — Implement Tenant CRUD endpoints
**Labels:** `plans`, `api`

- `POST /api/tenants` — create tenant with hierarchy validation
- `GET /api/tenants/{id}` — single tenant detail
- `GET /api/tenants` — list with optional parent filter
- `DELETE /api/tenants/{id}` — restricted (only if no descendants)
- ProblemDetails on validation errors

**Acceptance criteria:**
- [x] Create endpoint validates hierarchy via TenantHierarchyService
- [x] Delete endpoint returns 409 if tenant has descendants
- [x] List endpoint supports `?parentId=X` filter
- [x] All errors return ProblemDetails

---

### #7 — Implement Tenant Move operation
**Labels:** `plans`, `domain`, `api`

- `PATCH /api/tenants/{id}/parent` — assign new parent
- Re-validate depth, cycle, type consistency
- Use `SELECT ... FOR UPDATE` on affected subtree to prevent race conditions
- Emit `TenantHierarchyChanged` audit event

**Acceptance criteria:**
- [x] Move respects all hierarchy invariants
- [x] Concurrent move attempts on same subtree are serialized
- [x] Audit event includes old and new parent

---

### #8 — Define Plan and TenantPlanAssignment entities
**Labels:** `plans`, `domain`, `database`

- `Plan` entity (`Id`, `OwnerTenantId`, `Name`, `MonthlyQuota`, `RateLimitCapacity`, `RefillRatePerSecond`)
- `TenantPlanAssignment` entity (`Id`, `TenantId`, `PlanId`, `ValidFrom`, `ValidUntil`)
- EF Core configuration with FK constraints
- Index on `TenantId, ValidFrom` for current-plan queries
- Migration

**Acceptance criteria:**
- [x] Plan and Assignment entities match scope data model
- [x] FK constraints in place
- [x] Migration applies cleanly

---

### #9 — Implement Plan management endpoints
**Labels:** `plans`, `api`

- `POST /api/plans` — create plan owned by a tenant
- `GET /api/plans/{id}` — plan detail
- `GET /api/plans` — list plans (filterable by owner)
- `PATCH /api/plans/{id}` — update plan limits

**Acceptance criteria:**
- [x] Plan create endpoint validates owner exists
- [x] Plan update changes are validated against ceiling rules (per-tenant)
- [x] List supports `?ownerId=X` filter

---

### #10 — Implement Plan Assignment with per-tenant ceiling check
**Labels:** `plans`, `domain`, `api`

- `POST /api/tenants/{id}/plan` — assign plan to tenant
- Validate sub-tenant's plan limits ≤ parent's plan limits
- Reject with `DomainException("plan.exceeds_parent_limit")` on violation
- Detect aggregate overbooking (sum of sibling limits > parent limit)
- On overbooking: succeed, emit `AggregateLimitExceeded` audit event, include warning in response

**Acceptance criteria:**
- [x] Per-tenant ceiling violation rejected
- [x] Aggregate overbooking succeeds with warning
- [x] Warning is visible in response payload
- [x] Audit event recorded for overbooking case14v 
- [x] Unit tests cover both scenarios

---

### #11 — Define ApiKey entity with hash-only persistence
**Labels:** `plans`, `domain`, `database`

- `ApiKey` entity (`Id`, `TenantId`, `KeyHash`, `Scopes`, `CreatedAt`, `ExpiresAt`, `RevokedAt`, `SupersededBy`)
- `KeyHash` is SHA-256 of plaintext key (plaintext never persisted)
- Index on `KeyHash` for lookup
- Migration

**Acceptance criteria:**
- [x] Plaintext key returned only once at creation
- [x] Database stores only hash
- [x] Index supports O(1) lookup by hash

---

### #12 — Implement API Key creation endpoint
**Labels:** `plans`, `api`, `auth`

- `POST /api/tenants/{id}/api-keys` — create new API key
- Generate cryptographically secure random key
- Persist hash, return plaintext to caller (only once)
- Set scopes from request body

**Acceptance criteria:**
- [x] Plaintext key only in HTTP response, never logged or persisted
- [x] Hash uses SHA-256
- [x] Scopes default to `["check"]` if not provided

---

### #13 — Set up OIDC integration with Keycloak
**Labels:** `plans`, `auth`, `setup`

- Configure Plans.Api to validate JWTs from Keycloak realm
- Realm setup script in `infra/keycloak/realm-export.json` (root admin, sample reseller, sample customers)
- JWT validation middleware on admin endpoints
- Refresh token flow documented in README

**Acceptance criteria:**
- [x] Admin endpoints reject unauthenticated requests with 401
- [x] Valid JWT from Keycloak grants access
- [x] Realm export auto-imports on Compose startup

---

### #14 — Implement policy-based authorization for admin endpoints
**Labels:** `plans`, `auth`

- Define policies: `RootAdminOnly`, `TenantAdmin`, `ResellerOrAbove`
- Apply policies via `[Authorize(Policy = "...")]` on endpoints
- Map JWT claims to policy decisions

**Acceptance criteria:**
- [x] Root-only operations (e.g., create reseller) reject non-root
- [x] Tenant-admin operations accept tenant-scoped admin tokens
- [x] Unit tests verify policy decisions

---

### #15 — Implement resource-based authorization handler for tenant subtree
**Labels:** `plans`, `auth`

- Custom `IAuthorizationHandler` resolving caller's tenant subtree at request time
- Validate target resource (plan, sub-tenant) belongs to caller's subtree
- Use cached hierarchy resolution (Redis-backed in later issue)

**Acceptance criteria:**
- [x] Reseller can modify own sub-tenant's plan
- [x] Reseller cannot modify unrelated tenant's plan (403)
- [x] Customer cannot modify any plan (403)

---

### #16 — Set up GitHub Actions CI pipeline for Plans Service
**Labels:** `setup`

- Build, lint, unit tests on push and PR
- Integration tests with Testcontainers (PostgreSQL)
- Format check via `dotnet format`

**Acceptance criteria:**
- [x] Pipeline triggers on push to `main` and on PRs
- [x] All steps pass on clean repo
- [x] Test results visible in PR view

---

### #17 — Write ADR-001: Tenant Hierarchy
**Labels:** `documentation`

- Already drafted in initial planning phase
- Move to `docs/adrs/001-tenant-hierarchy.md`
- Verify all referenced ADRs exist or are placeholder-linked

**Acceptance criteria:**
- [x] ADR follows Ingestor format
- [x] Stored in `docs/adrs/001-tenant-hierarchy.md`

---

### #18 — Write ADR-002: Plan Inheritance and Constraint Validation
**Labels:** `documentation`

- Document soft-limit decision with audit warning
- Include enforcement-counter independence rationale
- Stored in `docs/adrs/002-plan-inheritance.md`

**Acceptance criteria:**
- [x] ADR documents banking-model semantics
- [x] Trade-offs explicit (no system-enforced safety net)

---

## M2: Plans Lifecycle & Events

### #19 — Implement API Key rotation with grace period
**Labels:** `plans`, `auth`, `api`

- `POST /api/api-keys/{id}/rotate` — generate new key, link old via `SupersededBy`
- Configurable grace period (default 24h) during which both keys are valid
- Old key's `RevokedAt` set after grace expiry (background job)

**Acceptance criteria:**
- [x] Old key remains valid during grace period
- [x] New key is plaintext-returned only at rotation time
- [x] Background job revokes old key after grace
- [x] Unit tests cover both keys-active and grace-expired states

---

### #20 — Implement API Key revoke with immediate effect
**Labels:** `plans`, `auth`, `api`

- `DELETE /api/api-keys/{id}` — set `RevokedAt = NOW()`
- Emit `ApiKeyRevoked` outbox event for cache invalidation
- Already-rotated keys can also be force-revoked

**Acceptance criteria:**
- [x] Revoke is idempotent (second call has no effect)
- [x] Outbox event created in same transaction
- [x] Revoke during active grace period revokes both keys

---

### #21 — Define OutboxEntry entity for Plans Service
**Labels:** `plans`, `domain`, `database`, `messaging`

- `OutboxEntry` (`Id`, `EventType`, `Payload`, `Status`, `CreatedAt`, `LockedAt`, `ProcessedAt`)
- `OutboxStatus` enum: `Pending`, `Processing`, `Done`
- Index on `Status, CreatedAt` for polling
- Migration

**Acceptance criteria:**
- [x] Outbox entry created in same transaction as domain event source
- [x] Index supports efficient polling

---

### #22 — Implement Outbox publisher with Kafka delivery
**Labels:** `plans`, `messaging`

- BackgroundService polls `OutboxEntry` table
- `SELECT ... FOR UPDATE SKIP LOCKED` for concurrency safety
- Publish to `plans.changes` topic with `tenantId` as partition key
- Mark entry `Done` only after successful Kafka acknowledgment
- Retry on transient Kafka failures

**Acceptance criteria:**
- [x] Outbox entries are published in creation order per tenant
- [x] Two publisher instances don't double-send
- [x] Kafka outage delays processing but doesn't lose entries

---

### #23 — Define Kafka topics and event schemas
**Labels:** `messaging`, `documentation`

- `plans.changes` topic with `tenantId` partition key
- `usage.events` topic with `tenantId` partition key
- JSON event payloads with `event_version` field
- Document schema versioning convention in ADR-007

**Acceptance criteria:**
- [x] Topics auto-created on Compose startup with correct partition counts
- [x] Event payload schemas defined in `Plans.Contracts.Events`
- [x] All event types have explicit `event_version`

---

### #24 — Write ADR-005: In-house Mediator Abstraction over MediatR
**Labels:** `documentation`

- Document choice of in-house minimal mediator abstraction over MediatR
- Address MediatR commercial license change as part of the trade-off
- Justify with: trivial pattern complexity, full control, no third-party dependency for a core service mechanism

**Acceptance criteria:**
- [x] ADR in `docs/adrs/005-mediator-abstraction.md`
- [x] Trade-offs explicit (library maturity vs. control and understanding)

---

### #25 — Write ADR-007: Kafka Topic Design and Partitioning
**Labels:** `documentation`

- Document partition key choice (`tenantId`)
- Topic retention strategies per topic type
- Consumer group strategy

**Acceptance criteria:**
- [x] ADR in `docs/adrs/007-kafka-topic-design.md`
- [x] Partition count rationale documented

---

### #26 — Integration tests for Plans Service with Testcontainers
**Labels:** `plans`, `testing`

- Hierarchy: insert at each depth, attempt insert beyond limit, cycle attempts
- Plan assignment: per-tenant ceiling, aggregate overbooking warning
- Key rotation: grace period, both-active state, post-grace state
- Outbox publishing: event reaches Kafka, ordering preserved

**Acceptance criteria:**
- [x] All tests run against real PostgreSQL and Redpanda
- [x] Tests pass in CI

---

## M3: Enforcement & Caching

### #27 — Initialize Enforcement Service solution structure
**Labels:** `setup`, `enforcement`

- Create `src/Enforcement` projects following same convention as Plans
- Own PostgreSQL database
- Test projects mirroring Plans setup

**Acceptance criteria:**
- [x] Enforcement.Domain has no outbound dependencies
- [x] Solution builds

---

### #28 — Implement Check API endpoint
**Labels:** `enforcement`, `api`

- `POST /check` — accepts API key in header, returns Allow/Deny with reason
- Auth handler reads API key, computes hash, looks up in cache
- Response payload includes tenant ID, plan, decision reason
- Sub-10ms p95 latency target on cache hit

**Acceptance criteria:**
- [x] Valid API key returns Allow with metadata
- [x] Unknown API key returns Deny with reason `unknown_key`
- [x] Revoked API key returns Deny with reason `revoked_key`

---

### #29 — Implement Plan Resolution cache in Redis
**Labels:** `enforcement`, `caching`

- Cache key: `plan:resolution:{apiKeyHash}`
- Value: resolved tenant + effective plan + limits as JSON
- Cache-aside pattern: check cache first, fall back to Plans HTTP call
- TTL 5 minutes

**Acceptance criteria:**
- [x] First request triggers Plans HTTP call and caches result
- [x] Subsequent requests served from cache
- [x] Cache miss recovery is observable in traces

---

### #30 — Implement synchronous HTTP client for Enforcement → Plans
**Labels:** `enforcement`, `reliability`

- Polly-based HTTP client with timeout (200ms hard) and circuit breaker
- Retry once with 50ms backoff on transient failure
- On Plans outage: extend stale cache TTL, log degraded mode
- Signed Internal JWT for service-to-service auth

**Acceptance criteria:**
- [x] Request succeeds within timeout under normal load
- [x] Plans outage triggers circuit breaker after threshold
- [x] Stale cache continues serving during outage

---

### #31 — Implement Pub/Sub subscriber for cache invalidation
**Labels:** `enforcement`, `caching`, `messaging`

- Subscribe to Redis channel `metricgate:invalidations`
- Route events to handlers by event type (`PlanUpdated`, `ApiKeyRevoked`, etc.)
- Implement tag-based eviction using Redis sets
- TTL backstop on every cache entry

**Acceptance criteria:**
- [x] Plan update message evicts all cached resolutions for that plan
- [x] API key revoke evicts single entry
- [x] Subscriber reconnects on transient Redis disconnects
- [x] Unit tests verify routing logic

---

### #32 — Implement tag-based eviction for hierarchy cascade
**Labels:** `enforcement`, `caching`

- Tag each cache entry with subtree root tenant ID
- On `TenantHierarchyChanged`: SMEMBERS tag set, DEL all keys, DEL tag set
- Tag set TTL exceeds longest tagged value TTL

**Acceptance criteria:**
- [x] Hierarchy change evicts all entries in affected subtree
- [x] Tag membership re-added on every value write
- [x] Stale tag set entries don't cause errors

---

### #33 — Write ADR-003: Cache Invalidation Strategy
**Labels:** `documentation`

- Document combined TTL + Pub/Sub + tag-based approach
- Justify each strategy per scenario
- Stored in `docs/adrs/003-cache-invalidation.md`

**Acceptance criteria:**
- [x] ADR includes all three mechanisms with trade-offs

---

### #34 — Implement Tenant Hierarchy cache in Enforcement
**Labels:** `enforcement`, `caching`

- Cache key: `tenant:hierarchy:{tenantId}` with parent chain
- Cache key: `tenant:subtree:{tenantId}` with descendant set
- Tag-based invalidation on `TenantHierarchyChanged`
- TTL 1 hour

**Acceptance criteria:**
- [x] Hierarchy resolution served from cache
- [x] Move event invalidates affected entries
- [x] Cache miss falls back to Plans HTTP call

---

### #35 — First hot-path benchmark with BenchmarkDotNet
**Labels:** `enforcement`, `testing`

- BenchmarkDotNet project measuring `/check` endpoint latency
- Cache hit scenario, cache miss scenario
- Report p50, p95, p99 in CI artifact

**Acceptance criteria:**
- [x] Benchmark runs locally and produces report
- [x] p95 < 10ms on cache hit
- [x] Cache miss latency documented (no hard target)

---

## M4: Counters & Rate Limits

### #36 — Implement fixed-window counter with INCR and TTL
**Labels:** `enforcement`, `caching`

- Counter key: `quota:counter:{tenantId}:{period}:{windowStart}`
- `INCR` followed by `EXPIRE` aligned to window end
- Window types: monthly, daily, hourly
- Counter rollback via `DECR` on quota deny

**Acceptance criteria:**
- [x] Counter increments correctly under concurrent load
- [x] TTL aligns with window boundary
- [x] Rollback decrements correctly
- [x] Unit tests cover boundary scenarios

---

### #37 — Implement token bucket Lua script for rate limiting
**Labels:** `enforcement`, `caching`

- Lua script in `Enforcement.Infrastructure/scripts/token-bucket.lua`
- Atomic check-and-decrement with refill calculation
- Bucket key: `ratelimit:bucket:{tenantId}` with `{tokens, last_refill}`
- Loaded via `EVAL` or `EVALSHA`, hash cached after first load

**Acceptance criteria:**
- [x] Script returns Allow when tokens available
- [x] Script returns Deny when tokens exhausted
- [x] Refill calculation accurate to capacity cap
- [x] Concurrent calls don't double-decrement
- [x] Tested against real Redis via Testcontainer

---

### #38 — Wire enforcement pipeline: rate limit → quota → emit event
**Labels:** `enforcement`, `reliability`

- Order: rate limit first, then quota, then usage event publish
- On quota deny after rate limit pass: rollback quota counter
- Counter rollback only for fixed window, not for token bucket

**Acceptance criteria:**
- [x] Rate-limit deny doesn't increment quota counter
- [x] Quota deny after rate-limit pass triggers DECR
- [x] Both checks complete in single request lifetime
- [x] Integration tests verify each deny path

---

### #39 — Implement local outbox buffer for usage events
**Labels:** `enforcement`, `messaging`, `reliability`

- Buffer Kafka publish failures in local PostgreSQL outbox
- Background worker drains buffer when Kafka recovers
- Allow decision is not blocked by Kafka availability

**Acceptance criteria:**
- [x] Kafka outage doesn't block Allow responses
- [x] Buffered events are sent in order after recovery
- [x] Buffer size is bounded (configurable)

---

### #40 — Write ADR-004: Counter Strategy
**Labels:** `documentation`

- Document fixed-window plus token bucket choice
- Order rationale (rate limit first)
- Rollback semantics asymmetry
- Stored in `docs/adrs/004-counter-strategy.md`

**Acceptance criteria:**
- [x] ADR addresses boundary burst issue
- [x] Lua script maintenance trade-off documented

---

### #41 — Hot-path benchmarks under sustained load
**Labels:** `enforcement`, `testing`

- BenchmarkDotNet scenario: sustained throughput at fixed RPS
- Measure p50/p95/p99 over 1 minute warm cache
- Document numbers in README and ADR

**Acceptance criteria:**
- [x] Benchmarks runnable via `dotnet run -c Release`
- [x] Results stable across runs
- [x] Results published in `docs/benchmarks.md`

---

### #42 — Integration tests for Enforcement Service
**Labels:** `enforcement`, `testing`

- Cache hit / miss path
- Plan change propagation via Pub/Sub
- Hierarchy cascade invalidation
- Rate limit boundary, quota boundary, both
- Kafka outage tolerance

**Acceptance criteria:**
- [x] All tests pass against Testcontainers stack
- [x] Tests run in CI

---

## M5: Usage Service

### #43 — Initialize Usage Service solution structure
**Labels:** `setup`, `usage`

- Create `src/Usage` projects following same convention
- Own PostgreSQL database with monthly partitioning support
- Test projects

**Acceptance criteria:**
- [x] Usage.Domain has no outbound dependencies
- [x] Solution builds

---

### #44 — Implement Kafka consumer for usage.events
**Labels:** `usage`, `messaging`

- Consumer group `usage-service`
- Manual offset commits after successful persistence
- Configurable parallelism per partition
- Backpressure handling

**Acceptance criteria:**
- [x] Consumer reads from `usage.events`
- [x] Offsets are committed only after DB write
- [x] Consumer survives partition rebalance

> **Wire-contract note:** As of #62 the consumer deserializes
> `EventId`, `TenantId`, `PlanId`, `ApiKeyId`, `Allowed`, `DenyReason`,
> `OccurredAt`. `ApiKeyHash` is no longer published.

---

### #45 — Define UsageEvent entity with monthly partitioning
**Labels:** `usage`, `domain`, `database`

- `UsageEvent` (`Id`, `EventId`, `TenantId`, `ApiKeyId`, `Timestamp`, `Endpoint`, `Allowed`, `ResponseTimeMs`)
- PostgreSQL declarative partitioning by `Timestamp` month
- Unique index on `EventId` for idempotency
- `ApiKeyId` is supplied by the producer as of #62. `Endpoint` and
  `ResponseTimeMs` are caller-supplied (Enforcement cannot know them) and are
  **nullable**.

**Acceptance criteria:**
- [x] Partitions auto-created via background job
- [x] Idempotency check prevents duplicate inserts
- [x] Old partitions can be detached for archival

---

### #46 — Implement idempotent persistence with Event ID dedup
**Labels:** `usage`, `reliability`

- Check `EventId` against last 24 hours of events before insert
- Use `INSERT ... ON CONFLICT DO NOTHING` on `EventId` index
- Log duplicates as info, not error

**Acceptance criteria:**
- [x] Duplicate events from Kafka redelivery are silently ignored
- [x] Insert performance unaffected by dedup check
- [x] Unit tests cover both insert and skip paths

---

### #47 — Implement aggregation worker
**Labels:** `usage`, `domain`

- Background worker computing `UsageAggregate` for each completed period
- Trigger: cron-like schedule (hourly, daily, monthly)
- Idempotent: re-running for same period overwrites

**Acceptance criteria:**
- [x] Hourly aggregate computed within 5 minutes of period end
- [x] Re-running for completed period produces identical result
- [x] Worker handles partition boundaries correctly

> Worker recomputes the last N completed periods per grain on a short interval
> (default 60s). Idempotency is enforced by an upsert (`ON CONFLICT … DO UPDATE`)
> on the unique (TenantId, Granularity, Period) index. Pure period math lives in
> `AggregationPeriod` (unit-tested); the SQL rollup is integration-tested. Built
> together with #48.

---

### #48 — Define UsageAggregate entity
**Labels:** `usage`, `domain`, `database`

- `UsageAggregate` (`Id`, `TenantId`, `Granularity`, `Period`, `TotalCalls`, `AllowedCalls`, `DeniedCalls`, `ComputedAt`)
- Index on `TenantId, Period` for report queries; unique `(TenantId, Granularity, Period)` as the upsert target
- Migration

**Acceptance criteria:**
- [x] Index supports efficient report queries
- [x] Migration applies cleanly

> Added a `Granularity` enum (Hourly/Daily/Monthly) beyond the original column
> list, so one tenant/period can hold an aggregate per grain. Built together
> with #47.

---

### #49 — Implement plans.changes consumer for hierarchy read model
**Labels:** `usage`, `messaging`

- Separate consumer for `plans.changes` topic
- Maintain denormalized `TenantHierarchyReadModel` table
- React to `TenantCreated`, `TenantHierarchyChanged`, `TenantDeleted` events

**Acceptance criteria:**
- [x] Read model stays in sync with Plans within seconds
- [x] Consumer survives Plans outage (events accumulate, then drain)
- [x] Read model supports efficient subtree queries

> Plans did not publish the tenant events this consumer needs, so the producer
> side was built too: TenantService/TenantMoveService now emit
> TenantCreated/HierarchyChanged/Deleted to the plans.changes outbox (each atomic
> with its DB change; tenant delete switched to a tracked delete for that). The
> read model is an adjacency list (TenantHierarchyReadModel); subtrees resolve via
> a recursive CTE over an indexed ParentId. The consumer ignores non-tenant
> plans.changes events (e.g. ApiKeyRevoked).

---

### #50 — Implement Reports API with subtree authorization
**Labels:** `usage`, `api`, `auth`

- `GET /api/reports/usage/{tenantId}` — usage report for tenant
- Resource-based authorization: caller must be in tenant's ancestor chain
- Reseller sees own and sub-tenant aggregates
- Customer sees only own data

**Acceptance criteria:**
- [x] Reseller can read sub-tenant report
- [x] Customer cannot read another customer's report (403)
- [x] Root admin can read any report
- [x] Pagination supported for large date ranges

> The report is a **subtree rollup**: usage is summed across the requested tenant
> and all its descendants (per period). Authorization mirrors Plans — a resource
> based `TenantSubtreeRequirement`/handler over the Usage hierarchy read model
> (root-admin bypass; otherwise caller must be the tenant or an ancestor). Paging
> is **keyset** on `Period` (cursor = last period seen), suited to large ranges.

---

### #51 — Write ADR-008: Idempotency for Usage Events
**Labels:** `documentation`

- Document EventId-based dedup approach
- 24-hour dedup window justification
- Trade-offs (storage cost, dedup completeness)
- Stored in `docs/adrs/008-idempotency-usage-events.md`

**Acceptance criteria:**
- [x] ADR addresses at-least-once delivery from Kafka
- [x] Window size rationale documented

---

### #52 — Integration tests for Usage Service
**Labels:** `usage`, `testing`

- Event persistence with idempotency
- Aggregation correctness
- Hierarchy read model sync
- Reports API with authorization scenarios

**Acceptance criteria:**
- [x] All tests pass against Testcontainers stack
- [x] Tests run in CI

> Coverage (Tests.Usage.Integration, Testcontainers Postgres + Redpanda):
> persistence + idempotency and aggregation/hierarchy were added with their
> features (#46/#47/#49). This issue adds the two gaps: HTTP-level Reports API
> authorization (a WebApplicationFactory + header-driven test auth scheme:
> reseller→sub-tenant 200, customer→other 403, self 200, root 200, anonymous
> 401) and an end-to-end Kafka path (produce to usage.events → real
> UsageEventConsumer persists → redelivery deduplicates).

---

## M6: Hardening & Documentation

### #53 — End-to-end OpenTelemetry trace propagation
**Labels:** `observability`

- Trace context propagated across HTTP (Enforcement → Plans)
- Trace context propagated across Kafka (Plans → Usage, Enforcement → Usage)
- Single trace visible in Jaeger from API consumer call to Usage persistence
- Note: Plans → Enforcement invalidation is Redis pub/sub, not Kafka. Out of scope for the request-path trace; tracking traceparent-over-Redis as a separate follow-up.

**Acceptance criteria:**
- [ ] Single trace spans all three services for one request
- [ ] Kafka events carry trace context as headers
- [ ] Jaeger UI shows complete chain

---

### #54 — Health checks for all services
**Labels:** `observability`, `api`

- `/health` endpoint per service
- Plans: DB connectivity
- Enforcement: DB + Redis + Plans HTTP probe
- Usage: DB + Kafka consumer lag check
- Docker Compose health-based startup ordering

**Acceptance criteria:**
- [x] Each health endpoint returns Healthy/Degraded/Unhealthy
- [x] Compose starts services in dependency order
- [x] Stale Kafka consumer reported as Degraded

**Resolution:** custom `IHealthCheck`s (no new NuGet) behind `MapHealthChecks("/health")` with a
JSON writer (overall + per-check status). Plans: DB. Enforcement: DB (Unhealthy) + Redis
(Degraded) + Plans HTTP probe (Degraded) — severities follow the #55 degradation design.
Usage: DB + Kafka consumer staleness via a `ConsumerHeartbeat` the consume loop ticks each
poll; the check reports Degraded past a 30s threshold (stuck/dead thread, not idleness;
unit-tested). The 3 app services were added to `docker-compose.yml` with `depends_on …
service_healthy` (enforcement also waits on plans-api) and a curl `/health` container probe;
verified all three reach `healthy` with ordering respected. Also added a Redpanda INTERNAL
listener (`redpanda:29092`) so in-cluster Kafka clients resolve correctly.

> Two incidental fixes were required to boot the services in Compose: Enforcement crashed on
> startup when Redis was not instantly connectable (`AbortOnConnectFail=true`) — set to false so
> it boots and the health check can report Redis as Degraded; and the Dockerfiles' publish step
> dropped `--no-restore` to avoid a transitive analyzer restore gap (NETSDK1064).

---

### #55 — Failure tests across services
**Labels:** `testing`, `reliability`

- Plans down → Enforcement uses stale cache
- Redis down → Enforcement degrades to direct Plans calls
- Kafka down → Usage events buffer locally, drain on recovery
- Hierarchy cycle attempt → rejected with clear error

**Acceptance criteria:**
- [x] Each failure mode has explicit test
- [x] System behavior under failure is documented

**Resolution:** three modes were already implemented + tested (Plans-down stale cache →
`KeyResolutionCacheTests`; Kafka-down buffer/drain → `KafkaOutageToleranceTests`; hierarchy
cycle → `TenantHierarchyServiceTests`). The fourth — **Redis down → direct Plans calls** — was
*not* implemented: `RedisKeyResolutionService` had no try/catch around the cache access, so a
Redis outage propagated and failed `/check`. Implemented the degradation (catch `RedisException`
→ direct Plans call, uncached; best-effort cache writes; both-down → deny) and unit-tested it
(`RedisKeyResolutionServiceTests`). All four behaviors documented in `docs/failure-modes.md`.

> The Redis-down gap was a real reliability bug surfaced by writing the failure test, not just a
> missing test — fixed here alongside #67's startup-resilience fix.

---

### #56 — Edge case tests
**Labels:** `testing`, `reliability`

- API key rotation during active requests
- Tenant move during cache hit
- Concurrent plan assignment to siblings
- Hierarchy depth limit boundary

**Acceptance criteria:**
- [x] Each edge case has integration test
- [x] Behavior matches scope expectations

**Resolution:** two edge cases already had integration coverage and were verified, two were
added:
- **Hierarchy depth limit boundary** — `TenantHierarchyIntegrationTests` (depth 1/2/3 succeed,
  depth 4 throws `tenant.depth_exceeded`).
- **Tenant move during cache hit** — `CacheInvalidationTests.TenantHierarchyChanged_EvictsAllTaggedKeysAndTagSet`
  (a hierarchy change evicts the tenant's tagged cache entries). End-to-end move→evict is still
  gated on the #64 Kafka→Redis bridge; until then a cache hit survives until TTL/invalidation.
- **Concurrent plan assignment to siblings** *(new)* — `PlanAssignmentIntegrationTests.AssignPlan_ConcurrentSiblings_BothSucceedAndPersist`:
  two siblings assigned in parallel (separate scopes/DbContexts), each within the parent ceiling
  but together overbooking it; both succeed and persist (overbooking is a warning, never a
  rejection), confirming no race wrongly rejects.
- **API key rotation during active requests** *(new)* — `ApiKeyRotationIntegrationTests.RotateAsync_OldAndNewKeyHash_BothResolveActiveDuringGrace`:
  after rotation both the old and new key hashes resolve with `IsRevoked=false` during the grace
  window, so an in-flight request holding the old key keeps authorizing. Post-grace inactivity is
  covered by `RotateAsync_OldKeyInactiveAfterGraceExpiry`.

> Behaviors match scope: overbooking allowed under concurrency, rotation grace honored on the
> resolve path, depth ceiling enforced at the boundary, cache eviction on hierarchy change.

---

### #57 — Write ADR-006: Service Communication
**Labels:** `documentation`

- Document sync HTTP + async Kafka pattern
- Justify why Plans is the only synchronous dependency
- Stored in `docs/adrs/006-service-communication.md`

**Acceptance criteria:**
- [ ] ADR addresses degradation strategy

---

### #58 — Write ADR-009: Service-to-Service Authentication
**Labels:** `documentation`

- Document choice between mTLS and Internal JWT
- Justify selected approach for the deployment context
- Stored in `docs/adrs/009-service-to-service-auth.md`

**Acceptance criteria:**
- [ ] ADR addresses both options with trade-offs
- [ ] Implementation details for chosen path

---

### #59 — Write runbook
**Labels:** `documentation`

- How to investigate stuck enforcement decisions
- How to handle Kafka consumer lag
- How to recover from Redis outage
- How to handle hierarchy corruption (manual DB intervention)

**Acceptance criteria:**
- [ ] Runbook in `docs/runbook.md`
- [ ] References real endpoints, log queries, Redis commands

---

### #60 — Finalize CI/CD pipeline for all services
**Labels:** `setup`

- Per-service build, test, lint
- Cross-service integration tests in dedicated job
- Docker image build verification
- Branch protection rules documented

**Acceptance criteria:**
- [ ] Pipeline runs green on `main`
- [ ] PR builds include all test results
- [ ] Failing test blocks merge

---

### #61 — Write project README
**Labels:** `documentation`

- Already drafted in initial planning phase
- Verify all referenced ADRs and docs exist
- Update benchmark numbers from real measurements
- Cross-link to scope, ADRs, runbook

**Acceptance criteria:**
- [ ] README gives a reviewer everything to understand and run the project
- [ ] All internal links work
- [ ] Tech stack matches actual implementation

---

### #62 — Emit domain ApiKeyId in usage.events (producer contract fix)
**Labels:** `enforcement`, `plans`, `usage`, `messaging`, `tech-debt`

Cross-service follow-up surfaced by #44. The `usage.events` payload currently
carries `ApiKeyHash`, an internal lookup artifact, instead of the domain
`ApiKeyId` the Usage entity (#45) needs. `ApiKeyHash` should not travel on the
bus at all (security-sensitive, not a domain identifier). `ApiKeyId` originates
in Plans, so the fix cascades:

- **Plans** — the `/internal/resolve/{hash}` endpoint did not exist; built it
  (internal HS256 auth scheme, `ApiKeyResolutionService`, `KeyResolutionResponse`
  with `ApiKeyId`)
- **Enforcement** — threaded `ApiKeyId` through `PlansResolutionDto` → `KeyResolution`
  → Redis cache value → `CheckService`; replaced `ApiKeyHash` with `ApiKeyId` on
  the published `UsageEvent`; added a producer-stamped `EventId` for idempotency (#46)
- **Usage** — consumer DTO now carries `EventId` + `ApiKeyId`

**Acceptance criteria:**
- [x] `usage.events` payload contains `ApiKeyId`, not `ApiKeyHash`
- [x] No security-sensitive hash is published to Kafka
- [x] Usage consumer DTO and #45 entity agree on `ApiKeyId`

> Done together with #46. Also delivered the previously-missing Plans resolve endpoint.

---

### #63 — Propagate trace context across Redis pub/sub invalidations (Plans → Enforcement)
**Labels:** `observability`, `caching`, `plans`, `enforcement`, `tech-debt`

Cross-service follow-up surfaced by #53. The Plans → Enforcement invalidation path
is Redis pub/sub (`metricgate:invalidations`), not Kafka, so it is excluded from the
#53 request-path trace. To get end-to-end causal linking in Jaeger between a Plans
plan/hierarchy change and the resulting Enforcement cache invalidation, the
`traceparent` (W3C Trace Context) must travel on the invalidation message.

- **InvalidationMessage** — add a `TraceParent` field (and optionally `TraceState`)
- **Enforcement** (publisher, the Kafka→Redis bridge built in #64) — stamp the current
  `Activity` context (carried on the Kafka `plans.changes` header) onto the Redis
  message when republishing
- **Enforcement** (`InvalidationSubscriber.OnMessage`) — restore `Activity` context
  from the message before invoking handlers, so handler spans link to the originating
  Plans trace

**Acceptance criteria:**
- [x] Invalidation messages carry `traceparent`
- [x] Enforcement invalidation handling appears as a linked span in Jaeger, parented
  to the originating Plans operation
- [x] No PII or security-sensitive data added to the message envelope

**Resolution:** unblocked by #64. Carried the W3C trace context across the Redis hop, symmetric
to the #53 Kafka propagation (stamp on publish, restore on receive):
- `InvalidationMessage` gained optional, nullable `TraceParent` + `TraceState` fields — messages
  published before #63 (and any without an active trace) deserialize unchanged.
- `PlansChangesInvalidationBridge` stamps its consume span's context (already parented on the
  Kafka-header `traceparent`) onto the message before republishing to Redis.
- `MessagingDiagnostics.StartInvalidationActivity` restores both fields via
  `ActivityContext.Parse` and `InvalidationSubscriber` opens that span around the handler, so the
  eviction nests under a span parented on the originating Plans trace. Reused the existing
  `MetricGate.Enforcement.Messaging` ActivitySource (already exported) — no new source.

Only W3C trace/span ids + flags + opaque vendor key/values travel — no payload, no PII. Verified
end-to-end against real Redpanda + Redis (`PlansChangesBridgeTests`): a `plans.changes` message
with a known `traceparent` header yields a subscriber-side `metricgate:invalidations process` span
that carries the same trace-id and is parented (not a new root). `InvalidationMessageTests` covers
the round-trip and back-compat with trace-less messages.

> Deferred from #53 — out of scope for the single request-path trace. Was blocked on #64 (the
> Redis invalidation publisher / Kafka→Redis bridge), which is now in place to stamp `traceparent`.

---

### #64 — Bridge `plans.changes` (Kafka) → Redis invalidation channel in Enforcement
**Labels:** `enforcement`, `caching`, `messaging`, `reliability`, `tech-debt`

Cross-service follow-up surfaced by #53. Closes a planning gap between #22 and #31:
Plans publishes plan/key/hierarchy changes to the **Kafka** `plans.changes` topic
(outbox, #20–#22), but Enforcement's cache invalidation only listens on the **Redis**
pub/sub channel `metricgate:invalidations` (#31). Nothing connects the two — no code
publishes to that Redis channel, and Plans has zero Redis references. Production cache
invalidation Plans → Enforcement therefore does not work; entries only expire via the
TTL backstop.

Plans must not know about Enforcement's cache (keep the Kafka outbox as Plans' clean
boundary). The bridge belongs in Enforcement:

- **Enforcement** — `plans.changes` Kafka consumer (own consumer group), mapping each
  Kafka event type to the existing `InvalidationMessage` `EventType` contract
  (`PlanUpdated`, `ApiKeyRevoked`, `TenantHierarchyChanged`)
- **Enforcement** — republish the mapped message to Redis `metricgate:invalidations`
  for sub-ms fan-out to all Enforcement instances; the existing `InvalidationSubscriber`
  (#31) handles eviction unchanged
- **Idempotency / ordering** — tolerate redelivery and respect per-tenant ordering
  (Kafka partition key is already `tenantId`)

**Acceptance criteria:**
- [x] A real Plans plan/key/hierarchy change evicts the matching Enforcement cache
  entries end-to-end (Kafka → Redis → handler), not just via TTL
- [x] Kafka consumer uses a dedicated consumer group and survives redelivery
- [x] #42's "Plan change propagation via Pub/Sub" is re-tested against the real bridge,
  not an in-test hand-rolled Redis publish

**Resolution:** added `PlansChangesInvalidationBridge` (Enforcement.Infrastructure) — a
`plans.changes` Kafka consumer on its own group (`enforcement-plans-changes`) that maps each
cache-relevant event to the existing `InvalidationMessage` contract and republishes it to the
Redis `metricgate:invalidations` channel, where `InvalidationSubscriber` (#31) evicts
unchanged. Commits only after a successful Redis publish and seeks back on failure, so an
invalidation is never silently dropped; eviction is idempotent and per-tenant ordering is kept
via the Kafka partition key (`tenantId`), so redelivery is safe. Mapping is a pure, unit-tested
`PlansChangeInvalidationMapper`; the consumer continues the producer trace on receive, giving
#63 a publish site to stamp.

Closing the bridge surfaced two upstream gaps that meant the key/plan paths carried nothing to
evict by — both fixed in Plans (the Kafka outbox stays Plans' clean boundary, no Redis
dependency):
- `ApiKeyRevokedEvent` now carries `KeyHash` (Enforcement evicts by `plan:resolution:{hash}`,
  but the event previously held only `KeyId`).
- `PlanService.UpdateAsync` now emits `PlanUpdatedEvent` on the outbox (it changed plan limits
  but published nothing).

Verified end-to-end against real Redpanda + Redis (`PlansChangesBridgeTests`): a produced
`PlanUpdatedEvent` evicts the tagged cache entry through Kafka → Redis → handler; the three
mappings republish to the channel and unrelated events do not. `PlansChangeInvalidationMapper`
unit tests cover the mapping in isolation.

> Surfaced while scoping #53. #42's matching acceptance box was checked against a test
> that published to Redis directly, so the missing production publisher went unnoticed.
> Unblocks #63 (traceparent then has a publish site to stamp).

---

### #65 — Plans admin API returns 401: realm token missing `aud` claim
**Labels:** `plans`, `auth`, `setup`

Cross-service follow-up surfaced by #53. Tokens issued by the Keycloak dev realm
carry no `aud` claim, so the Plans admin API's JWT bearer validation rejects them
with 401. This blocks any flow that drives Plans through the admin API with a realm
token. Independent of trace propagation — it just surfaced while exercising the path.

Scope is the admin API only:

- **`/check` path** is unaffected (no Keycloak; API-key auth)
- **Enforcement → Plans internal resolve hop** (`/internal/resolve/{hash}`, #62) is
  unaffected — it uses the internal HS256 scheme, not realm JWTs

Fix options (pick one):

- **Keycloak** — add an audience mapper to the realm client so issued tokens carry the
  expected `aud` (preferred; keeps validation strict)
- **Plans.Api** — relax JWT bearer config (`ValidAudience` / `ValidateAudience`) to match
  what the realm actually issues

**Workaround used in #53:** seeded the Plans DB directly to bypass the admin API.

**Acceptance criteria:**
- [x] Valid realm token is accepted by the Plans admin API (no 401)
- [x] Audience validation behavior documented (mapper added, or relaxed config justified)
- [x] `/check` and internal resolve paths remain unchanged

**Resolution:** chose the strict option — added two `oidc-audience-mapper`s (`audience-plans` →
`metricgate-admin`, `audience-usage` → `metricgate-usage`) to the `metricgate-admin` client in
`infra/keycloak/realm-export.json`, so access tokens now carry `aud: [metricgate-admin,
metricgate-usage]`. JWT bearer validation stays strict on all services. This also unblocks the
Usage admin API (same `aud` gap). Verified live: `root-admin` password-grant token →
`POST /api/tenants` returns **201** (was 401). `/check` (API-key) and the internal HS256 resolve
hop were not touched.

> Surfaced while working #53. Bypassed there via direct DB seeding; now fixed properly via the
> audience mapper rather than left as a hidden workaround.

---

### #66 — Enforcement.Api crashes on startup: `AddAuthorization()` not registered
**Labels:** `enforcement`, `auth`, `bug`

Discovered while booting all three services for #53 verification. `Enforcement.Api/Program.cs`
calls `app.UseAuthorization()` but never registers `builder.Services.AddAuthorization()`, so the
service throws on startup:

```
System.InvalidOperationException: Unable to find the required services. Please add all the
required services by calling 'IServiceCollection.AddAuthorization' in the application startup code.
```

Enforcement had not been booted before (it was scaffolded), so the latent gap went unnoticed
until the service was actually started.

- **Enforcement.Api** — register `builder.Services.AddAuthorization()` next to the existing
  `AddAuthentication().AddJwtBearer(...)` so the authorization middleware has its services

**Acceptance criteria:**
- [x] `Enforcement.Api` starts without throwing
- [x] `AddAuthorization()` registered in `Program.cs`

> Fixed in the #53 branch (required to boot Enforcement at all for the end-to-end trace test).

---

### #67 — Enforcement crashes on startup when Redis is not instantly connectable
**Labels:** `enforcement`, `caching`, `reliability`, `bug`

Discovered while running Enforcement in Docker Compose for #54. The Redis multiplexer was
built with `ConnectionMultiplexer.Connect(connectionString)`, which defaults to
`AbortOnConnectFail=true` — it throws if the first connect attempt does not immediately
succeed. A singleton resolves it during host startup, so any blip (or Redis simply not ready
yet) crash-loops the whole service. This also defeats the #54 health design: Enforcement is
supposed to stay up and report Redis as Degraded (the hot path degrades to direct Plans
calls), not die.

- **Enforcement.Infrastructure** — parse the connection string into `ConfigurationOptions`,
  set `AbortOnConnectFail = false`, and connect with that, so the multiplexer connects in the
  background and keeps retrying instead of throwing at startup

**Acceptance criteria:**
- [x] Enforcement boots with Redis unavailable
- [x] `/health` reports Redis as Degraded (not a crash) while Redis is down
- [x] Multiplexer reconnects automatically once Redis returns

> Fixed in the #54 branch (required for the service to boot in Compose and for the Redis health
> check to function as designed).

---

## Summary

| Milestone                          | Issues   | Count |
|------------------------------------|----------|-------|
| M1: Plans Foundation               | #1–#18   | 18    |
| M2: Plans Lifecycle & Events       | #19–#26  | 8     |
| M3: Enforcement & Caching          | #27–#35  | 9     |
| M4: Counters & Rate Limits         | #36–#42  | 7     |
| M5: Usage Service                  | #43–#52  | 10    |
| M6: Hardening & Documentation      | #53–#61  | 9     |
| Cross-service follow-ups           | #62–#67  | 6     |
| **Total**                          |          | **67** |
