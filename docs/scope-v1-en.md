# Scope V1 — MetricGate: Tenant-aware Quota and Rate-Limiting Backend

## Core goal

A backend system that controls API consumption by SaaS tenants in real time: enforce plans, apply rate limits, persist usage, and support multi-level tenant hierarchies (reseller model). Three independent services communicate over HTTP and Kafka, each owning its own database.

## Domain context

A fictional SaaS platform that sells API access to its customers under monthly plans. The platform supports a reseller model: a reseller buys a large allocation and resells it to its own end customers — analogous to Stripe Connect, AWS Organizations, or Microsoft CSP.

Domain complexity does not come from the domain itself but from the constraints between tenants: hierarchy validation, plan inheritance, cache invalidation on hierarchy changes, authorization across subtrees.

> The domain context is intentionally realistic but not embellished. The value lies in the technical architecture: service boundaries, hot-path latency, caching strategies, authorization logic under hierarchy.

---

## Required features

### Tenant and plan management (Plans Service)

- Tenant CRUD with hierarchy validation (Root → Reseller → SubReseller → Customer)
- Plan definition (limits per period, rate-limit capacity, refill rate)
- Plan assignment to tenant with per-tenant ceiling check
- Aggregate overbooking permitted with audit event and warning (see ADR-002)
- Tenant move operation with re-validation of constraints
- API key creation per tenant
- API key rotation with configurable grace period
- API key revocation with immediate cache invalidation

### Real-time enforcement (Enforcement Service)

- Check API: `POST /check` with API key in header, returns `Allow` / `Deny` plus reason
- Plan resolution from Redis cache (TTL + Pub/Sub invalidation)
- Fixed-window counters for plan quotas (monthly, daily, hourly)
- Token bucket via Lua script for rate limits (second/minute level)
- Order: rate limit first, then quota
- Counter rollback on quota deny after rate-limit pass
- Sub-10ms p95 latency target on cache hit

### Usage persistence (Usage Service)

- Consumes `usage.events` from Kafka
- Idempotent persistence (event ID + dedup window)
- Aggregation worker: monthly, daily, hourly sums
- Reports API with tenant subtree authorization (reseller sees own and sub-tenant usage)

### Authentication and authorization

- API consumers: API key in header
- Tenant admins: OIDC via Keycloak → JWT with refresh tokens
- Service-to-service: internal JWT (or mTLS, decision in ADR-009)
- Policy-based authorization (role gates for key operations)
- Resource-based authorization (tenant subtree scoping via `IAuthorizationHandler`)
- Rate limiting also applied to admin APIs (same machinery)

### Cache and event infrastructure

- Redis as counter store, plan cache, hierarchy cache, session store
- Tag-based invalidation for cascade scenarios (see ADR-003)
- Pub/Sub channel `metricgate:invalidations` for immediate eviction
- TTL as backstop on every cache entry

### Operations

- Health checks per service (DB, Redis, Kafka)
- Structured logs with Serilog + correlation ID across service boundaries
- OpenTelemetry traces across the entire pipeline
- Docker Compose (all three services + PostgreSQL × 3 + Redis + Redpanda + Keycloak + Jaeger)
- CI pipeline (GitHub Actions)
- Integration tests with Testcontainers

---

## Architecture

### Topology — 3 microservices

| Service          | Role                                               |
|------------------|----------------------------------------------------|
| **Plans**        | Tenants, hierarchy, plans, API keys, lifecycle     |
| **Enforcement**  | Hot-path check, counters, rate limits              |
| **Usage**        | Event persistence, aggregation, reports            |

**Why three services:**

- Three distinctly different load profiles (see ADR-006): Plans is write-rare and configuration-heavy, Enforcement is latency-critical and horizontally scalable, Usage is write-heavy on ingest and query-heavy on reports
- Own database per service — no shared-database antipatterns
- Asynchronous communication via Kafka where eventual consistency is acceptable
- Synchronous HTTP communication only on the cache-miss path (Enforcement → Plans)

> Stronger than a modular monolith, but deliberately limited to three services. No distributed service mesh, no service-discovery overhead.

### Per-service architecture style: Clean Architecture

Each service follows Clean Architecture internally with horizontal layers (Domain, Application, Infrastructure, API). The choice is justified on the merits: Plans has a real domain with hierarchy invariants and plan inheritance constraints, Enforcement has token bucket semantics and counter rollback rules, Usage has aggregation logic. These domains warrant layered architecture over a slice-based approach.

Consistent style across all three services, because none of the services is small or feature-oriented enough that vertical slices would objectively fit better.

### Modules per service

#### Plans Service

1. **Tenant Hierarchy** — tenant CRUD, move operations, hierarchy validation
2. **Plans & Assignments** — plan definitions, plan assignments, aggregate validation
3. **API Keys** — key generation, rotation, revocation, scope management
4. **Event Publishing** — domain events to Kafka (`plans.changes`)

#### Enforcement Service

1. **Plan Resolution** — API key → tenant → effective plan, with cache
2. **Counter Logic** — fixed-window counters (quota), token bucket (rate limit)
3. **Authorization** — API key scope check, tenant match
4. **Cache Invalidation** — Pub/Sub subscriber, tag-based eviction
5. **Event Publishing** — usage events to Kafka (`usage.events`)

#### Usage Service

1. **Event Ingestion** — Kafka consumer, idempotent persistence
2. **Aggregation** — background worker for period sums
3. **Reports API** — subtree-scoped queries for tenant admins
4. **Hierarchy Read Model** — denormalized tenant hierarchy from `plans.changes`

#### Cross-cutting (all services)

- **Mediator pattern** with in-house minimal abstraction (~30 LOC, no MediatR)
- **Authorization pipeline** with policy- and resource-based handlers
- **Observability** with Serilog + OpenTelemetry
- **Health checks** for DB, cache, message bus

---

## Enforcement pipeline

The enforcement pipeline is the critical hot path. Every step is explicit, every step may deny.

### Pipeline steps

```
Request with API key
        │
        ▼
┌──────────────────────┐
│ 1. API key lookup    │ ─── Cache hit? ──┐
│                      │                  │
└──────────┬───────────┘                  │
           │ Cache miss                   │
           ▼                              │
┌──────────────────────┐                  │
│ 2. Plans Service     │                  │
│    HTTP call         │                  │
│    + cache write     │                  │
└──────────┬───────────┘                  │
           │                              │
           └────────► Tenant + Plan ◄─────┘
                            │
                            ▼
                  ┌──────────────────────┐
                  │ 3. Rate-limit check  │
                  │    Token bucket Lua  │
                  └──────────┬───────────┘
                             │ Allow
                             ▼
                  ┌──────────────────────┐
                  │ 4. Quota check       │
                  │    Fixed-window INCR │
                  └──────────┬───────────┘
                             │ Allow
                             ▼
                  ┌──────────────────────┐
                  │ 5. Usage event       │
                  │    Kafka publish     │
                  └──────────┬───────────┘
                             │
                             ▼
                       Allow + metadata
```

### Deny paths

| Step | Deny reason | Counter rollback |
|------|-------------|------------------|
| 1 | API key unknown or revoked | no |
| 2 | Plans service unreachable (degraded) | no |
| 3 | Rate limit reached | no (token already consumed, refills) |
| 4 | Quota reached | yes (DECR on counter) |
| 5 | Kafka publish failure | no (allow returned anyway, event buffered) |

> **Important:** Step 5 is not authoritative for the allow decision. If Kafka is unreachable, the usage event is held in a local outbox buffer and forwarded later. The system stays available; the usage report has at most a few minutes of lag in the worst case.

---

## Microservices communication

### Synchronous HTTP communication

Exactly one path is synchronous: Enforcement → Plans on cache miss.

| Aspect | Details |
|---|---|
| Auth | Internal JWT (see ADR-009) |
| Timeout | 200ms hard, with circuit breaker |
| Fallback | On Plans outage: extend stale cache, log "degraded mode" |
| Retry | Once with short backoff (50ms) |

### Asynchronous Kafka communication

All other service-to-service data flows through Kafka.

| Topic | Producer | Consumer | Purpose |
|---|---|---|---|
| `plans.changes` | Plans | Enforcement, Usage | Cache invalidation, read-model sync |
| `usage.events` | Enforcement | Usage | Usage persistence |
| `audit.events` | Plans, Usage | (future) | Audit trail aggregation |

**Conventions:**

- JSON payload, no schema registry in V1
- Versioning by convention (`event_version` field)
- Partition key = `tenantId` for ordering per tenant
- At-least-once delivery — idempotency in consumer

> **V2 perspective:** Schema registry with Avro for production hardening. Not in V1.

---

## Data model

Three services, three databases. Key entities per service follow.

### Plans Service

#### `Tenant`

| Field | Type | Description |
|---|---|---|
| `Id` | UUID | Primary key |
| `ParentId` | UUID? | FK → Tenant (nullable for root) |
| `Type` | enum | `Root`, `Reseller`, `SubReseller`, `Customer` |
| `Name` | string | Display name |
| `CreatedAt` | timestamp | Creation time |

Constraint: `(Type = Root AND ParentId IS NULL) OR (Type <> Root AND ParentId IS NOT NULL)` (see ADR-001).

#### `Plan`

| Field | Type | Description |
|---|---|---|
| `Id` | UUID | Primary key |
| `OwnerTenantId` | UUID | FK → Tenant (plan definition owner) |
| `Name` | string | e.g., "Pro Plan 10k" |
| `MonthlyQuota` | long | Monthly limit |
| `RateLimitCapacity` | int | Token bucket capacity |
| `RefillRatePerSecond` | float | Token refill |

#### `TenantPlanAssignment`

| Field | Type | Description |
|---|---|---|
| `Id` | UUID | Primary key |
| `TenantId` | UUID | FK → Tenant |
| `PlanId` | UUID | FK → Plan |
| `ValidFrom` | timestamp | Active from |
| `ValidUntil` | timestamp? | Active until (nullable for unbounded) |

#### `ApiKey`

| Field | Type | Description |
|---|---|---|
| `Id` | UUID | Primary key |
| `TenantId` | UUID | FK → Tenant |
| `KeyHash` | string | SHA-256 of key (plaintext never persisted) |
| `Scopes` | string[] | e.g., `["check", "read-usage"]` |
| `CreatedAt` | timestamp | Creation time |
| `ExpiresAt` | timestamp? | Optional |
| `RevokedAt` | timestamp? | If revoked |
| `SupersededBy` | UUID? | FK → ApiKey (on rotation, grace period) |

#### `OutboxEntry`

Standard outbox pattern for Kafka publishing after tenant or plan changes. Structure analogous to Ingestor.

### Enforcement Service

No PostgreSQL write model on the hot path. All state in Redis. Own PostgreSQL DB for:

- Configuration snapshots (which tenants, which plans — as denormalized read model from `plans.changes`, similar to a materialized view)
- Audit log of local enforcement decisions (optional, for debugging)

### Usage Service

#### `UsageEvent`

| Field | Type | Description |
|---|---|---|
| `Id` | UUID | Primary key |
| `EventId` | string | Unique event ID from Kafka (idempotency) |
| `TenantId` | UUID | FK → Tenant (denormalized) |
| `ApiKeyId` | UUID | FK → ApiKey (denormalized) |
| `Timestamp` | timestamp | Time of request |
| `Endpoint` | string | Endpoint called |
| `Allowed` | bool | Allowed or denied |
| `ResponseTimeMs` | int? | Latency (if reported by consumer) |

Partitioned by month for pruning and query efficiency.

#### `UsageAggregate`

| Field | Type | Description |
|---|---|---|
| `Id` | UUID | Primary key |
| `TenantId` | UUID | FK → Tenant |
| `Period` | string | e.g., `monthly:2026-05` |
| `TotalCalls` | long | Sum of all calls |
| `AllowedCalls` | long | Sum of allows |
| `DeniedCalls` | long | Sum of denies |
| `ComputedAt` | timestamp | Aggregation time |

#### `TenantHierarchyReadModel`

Denormalized hierarchy from `plans.changes` for efficient subtree queries in reports. Not authoritative — the truth lives in Plans.

---

## Tech stack

### Core

- .NET 10
- ASP.NET Core Minimal API
- Worker Service (BackgroundService)
- PostgreSQL 17
- EF Core 10

### Runtime / Infra

- Docker Compose (3 services + 3 PostgreSQL + Redis + Redpanda + Keycloak + Jaeger)
- GitHub Actions (build, test, lint per service)
- OpenTelemetry (traces + metrics across service boundaries)
- Serilog with structured JSON output and correlation IDs

### Caching and messaging

- Redis 8.2 (counters, plan cache, hierarchy cache, session store, Pub/Sub)
- Redpanda (Kafka API compatible, lighter than Kafka for solo setup)

### Auth

- Keycloak (OIDC provider)
- Internal JWT for service-to-service (issuer per service)

### Tests

- xUnit
- Shouldly
- NSubstitute
- Testcontainers (PostgreSQL, Redis, Redpanda)
- BenchmarkDotNet (hot-path latency cache hit/miss)
- NetArchTest (service boundary rules and Clean Architecture layer rules)

### API documentation

- Scalar (OpenAPI 3.1) per service
- ProblemDetails (RFC 9457) for all error cases

---

## Explicit non-goals

- **No frontend in V1** — pure APIs, OpenAPI/Scalar as surface. Angular admin UI is V2 and planned separately.
- **No Kubernetes** — Docker Compose is sufficient for solo setup
- **No cloud deployment** — runs locally, no Azure/AWS provisioning
- **No API gateway / reverse proxy** — Enforcement is a check service, not a Layer-7 proxy
- **No real billing integration** — overage events are persisted; no Stripe/Paddle connector
- **No multi-region replication** — single Redis, single Kafka per deployment
- **No schema registry** — JSON events, versioning by convention
- **No webhook notifications** — reports are pulled
- **No full observability stack** — OpenTelemetry to Jaeger is enough (Prometheus/Grafana already demonstrated in Ingestor)
- **No sliding-window quotas** — fixed window only in V1 (see ADR-004)
- **No service mesh communication** — direct HTTP and Kafka traffic

---

## Build order

12 weeks planned. Realistic estimate for solo development with production-grade ambition.

### Phase 1: Plans Service foundation (weeks 1–3)

- Solution structure, Docker Compose with PostgreSQL for Plans
- Clean Architecture layers established (Domain, Application, Infrastructure, API)
- In-house mediator abstraction implemented
- DB schema: `Tenant`, `Plan`, `TenantPlanAssignment`, `ApiKey`, `OutboxEntry`
- Tenant CRUD with hierarchy validation (adjacency list, depth check)
- Plan definition and plan assignment with per-tenant ceiling check
- API key creation with hash persistence
- OIDC integration with Keycloak (realm setup in Compose)
- First ADRs: ADR-001 Hierarchy, ADR-002 Plan Inheritance, ADR-005 Mediator abstraction

### Phase 2: Plans Service lifecycle and events (weeks 4–5)

- API key rotation with grace period and `SupersededBy` chaining
- API key revocation with outbox event
- Tenant move operation with constraint re-validation
- Aggregate overbooking detection with audit event
- Outbox polling and Kafka publishing to Redpanda
- ADR-007 Kafka Topic Design
- Integration tests with Testcontainers (PostgreSQL + Redpanda)

### Phase 3: Enforcement Service with caching (weeks 6–7)

- Solution structure for Enforcement, own PostgreSQL DB, Redis in Compose
- Clean Architecture layers consistent with Plans
- Check API with API key header auth
- Plan resolution cache in Redis (cache-aside)
- Synchronous HTTP communication Enforcement → Plans (Polly, circuit breaker)
- Pub/Sub subscriber for cache invalidation
- Tag-based eviction (`SADD`, `SMEMBERS`, `DEL`)
- ADR-003 Cache Invalidation
- First hot-path benchmarks with BenchmarkDotNet

### Phase 4: Counter and rate-limit logic (weeks 8–9)

- Fixed-window counter with `INCR` and TTL
- Token bucket Lua script for rate limits
- Counter rollback on quota deny
- Order rate-limit → quota hard-wired
- Usage event publishing to Kafka with local outbox buffer (resilience)
- ADR-004 Counter Strategy
- BenchmarkDotNet for cache hit / cache miss latency

### Phase 5: Usage Service (weeks 10–11)

- Solution structure for Usage, own PostgreSQL DB
- Clean Architecture layers consistent with the other services
- Kafka consumer for `usage.events` with idempotency (event ID dedup)
- Persistence in `UsageEvent` with monthly partitioning
- Aggregation worker for `UsageAggregate`
- `plans.changes` consumer for hierarchy read model
- Reports API with subtree authorization (resource-based)
- ADR-008 Idempotency for Usage Events

### Phase 6: Hardening, observability, documentation (week 12)

- OpenTelemetry trace propagation across all service boundaries (HTTP + Kafka)
- Health checks per service complete
- Failure tests: Plans unreachable, Redis gone, Kafka gone, hierarchy cycle attempt
- Edge cases: API key rotation during active requests, tenant move during cache hit
- ADR-006 Service Communication, ADR-009 Service-to-Service Auth final
- README, ADRs, runbook ("What to do with lost usage events?")
- CI/CD pipelines per service finalized

> **Reality check:** If phase 4 or 5 takes longer than planned, phase 6 is shortened. What must never be sacrificed: ADRs and README. What may be sacrificed (deferred to V1.1): full trace propagation setup, individual edge case tests.

---

## Documentation (planned ADRs)

| #   | Topic |
|-----|---|
| 001 | Tenant Hierarchy: Adjacency List with Bounded Depth |
| 002 | Plan Inheritance and Constraint Validation |
| 003 | Cache Invalidation Strategy |
| 004 | Counter Strategy: Fixed Window plus Token Bucket |
| 005 | In-house Mediator Abstraction over MediatR |
| 006 | Service Communication: Sync HTTP plus Async Kafka |
| 007 | Kafka Topic Design and Partitioning |
| 008 | Idempotency for Usage Events |
| 009 | Service-to-Service Authentication: mTLS vs. Internal JWT |

ADR-001 to ADR-004 are already written. ADR-005 to ADR-009 will be created during implementation of the corresponding phases.

---

## V2 outlook

See `scope-v2.md` (to be written separately):

- Angular + TypeScript admin frontend for tenant admins
- Cookie auth integration (was originally a required feature, deferred to V2)
- Schema registry with Avro for Kafka events
- Sliding-window quota option for selected plans
- Real cloud deployment pipeline (Azure Container Apps or Fly.io)
- Multi-stage performance tests under load
