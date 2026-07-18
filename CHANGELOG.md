# Changelog

Format based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versioning follows
[SemVer](https://semver.org/spec/v2.0.0.html).

## [2.0.0] — 2026-07-18

The auth-bearing frontend tier — an ASP.NET Core **BFF** and a zoneless, signal-first **Angular 21**
admin client. Full write-up: [Release notes — v2.0.0](docs/releases/v2.0.0.md).

### Added

- **BFF (`src/Bff`).** A single Duende.BFF process: server-side OIDC login/logout, silent token
  refresh, CSRF antiforgery, and same-origin serving of the Angular bundle. Tokens live server-side;
  the browser holds only an httpOnly session cookie ([ADR-010](docs/adrs/010-frontend-auth-bff.md)). ([#162](https://github.com/goldbarth/MetricGate/pull/162)–[#170](https://github.com/goldbarth/MetricGate/pull/170))
- **User authorization at the BFF.** Role + tenant-subtree containment enforced before any forward to
  Plans, which retains only service identity ([ADR-012](docs/adrs/012-bff-user-authorization.md), [ADR-013](docs/adrs/013-subtree-containment.md)). ([#176a](https://github.com/goldbarth/MetricGate/pull/209))
- **Angular admin client (`src/Web/Admin`).** Tenant-hierarchy navigation, plan definition,
  assignment with parent-ceiling validation, and a plan-inheritance view; signal-first with
  `httpResource`, RxJS reserved for time-dimensioned state ([ADR-011](docs/adrs/011-frontend-state-data-fetching.md)). ([#171](https://github.com/goldbarth/MetricGate/pull/171)–[#181](https://github.com/goldbarth/MetricGate/pull/181))
- **Check-path demo widget.** Fires `/check` through the BFF with the seeded demo key; renders
  allow/deny + reason + remaining counters, and a live request history (RxJS) visualizing token-bucket
  refill and fixed-window behaviour over time. ([#182](https://github.com/goldbarth/MetricGate/pull/182)–[#185](https://github.com/goldbarth/MetricGate/pull/185))
- **Enforcement `/check` counter state.** An additive, nullable `counters` object on an `allow`
  (remaining rate-limit tokens and monthly quota) — backward-compatible with V1 consumers. ([#183](https://github.com/goldbarth/MetricGate/pull/183))
- **Hardening & docs.** End-to-end auth-flow integration tests through the BFF; UI error-path
  coverage (backend down, 401, 403, 409, 422 → defined states, no silent failures); the V2 README
  section and ADR-011. ([#186](https://github.com/goldbarth/MetricGate/pull/186)–[#188](https://github.com/goldbarth/MetricGate/pull/188))

### Links

- [Release notes — v2.0.0](docs/releases/v2.0.0.md)
- [README — Admin frontend & BFF (V2)](README.md#admin-frontend--bff-v2)
- [Scope V2 (EN)](docs/scope-v2-en.md) · [V2 issues & milestones](docs/metricgate-v2-issues.md)

[2.0.0]: https://github.com/goldbarth/MetricGate/releases/tag/v2.0.0

## [1.0.1] — 2026-06-03

### Bug fixes

- **fix(plans):** Exempt OpenAPI and Scalar routes from auth fallback policy ([#158](https://github.com/goldbarth/MetricGate/pull/158))
    - `/openapi/v1.json` and `/scalar` returned `401` in browser
    - Global `FallbackPolicy` (`RequireAuthenticatedUser`) covered all routes without an explicit policy, including docs/OpenAPI endpoints
    - Added `.AllowAnonymous()` to `MapOpenApi()` and `MapScalarApiReference()`, matching the `/health` pattern and the Enforcement/Usage services

### Other changes

- CI: Split build and deploy into separate pipelines; add Usage API pipelines ([#153](https://github.com/goldbarth/MetricGate/pull/153) [#154](https://github.com/goldbarth/MetricGate/pull/154) [#155](https://github.com/goldbarth/MetricGate/pull/155) [#156](https://github.com/goldbarth/MetricGate/pull/156) [#157](https://github.com/goldbarth/MetricGate/pull/157))
- Docs: Add demo runbook instructions and AI-assisted development notes ([#160](https://github.com/goldbarth/MetricGate/pull/160) [#161](https://github.com/goldbarth/MetricGate/pull/161))

### Links

- [README](README.md)
- [Architecture Decision Records](docs/adrs)
- [Operational runbook](docs/runbook.md)

[1.0.1]: https://github.com/goldbarth/MetricGate/releases/tag/v1.0.1

## [1.0.0] — 2026-06-02

### Summary

First release. V1 is the backend: three independently deployable .NET services — **Plans**,
**Enforcement**, and **Usage** — that enforce tenant-aware quota and rate limits for SaaS APIs in
real time. Each service owns its own PostgreSQL database and communicates over HTTP and Kafka; the
only synchronous dependency is Enforcement → Plans on a cache miss. The Angular admin frontend
(V2) is a separate effort.

### Highlights

- **Sub-millisecond hot path.** The `POST /check` decision is served from Redis: measured p95
  **109 µs** on a cache hit (91× under the 10 ms budget), dropping to ~4 µs per request at 50
  concurrent callers ([benchmarks](docs/benchmarks.md)).
- **Two-hop cache invalidation under cascade.** A plan or hierarchy change in Plans flows
  `plans.changes` (Kafka) → Redis pub/sub → tag-based eviction across an entire tenant subtree,
  with a TTL backstop ([ADR-003](docs/adrs/003-cache-invalidation.md)).
- **Tenant isolation end to end.** Every query, cache key, and authorization decision is scoped to
  the caller's tenant subtree; hierarchy invariants (depth, cycles) are enforced with a recursive
  CTE ([ADR-001](docs/adrs/001-tenant-hierarchy.md)).
- **Distributed-systems patterns done properly.** Transactional outbox, idempotent usage ingest
  (`EventId` dedup), token-bucket rate limiting in a Redis Lua script, and end-to-end
  OpenTelemetry tracing across HTTP, Kafka, and Redis pub/sub.
- **Degrades, doesn't fall over.** Plans down → stale cache served; Redis down → direct resolve;
  Kafka down → usage events buffered in an outbox and drained on recovery ([failure modes](docs/failure-modes.md)).

### Demo Notes

#### Suggested demo flow

1. `cp .env.example .env && docker compose up -d` — builds and starts the full stack (3 services +
   PostgreSQL ×3, Redis, Keycloak, Redpanda, Jaeger).
2. Open the API references: Plans `http://localhost:5000/scalar`, Enforcement
   `http://localhost:5001/scalar`, Usage `http://localhost:5002/scalar`.
3. In Plans, create a tenant subtree → a plan → assign it → mint an API key (or use the seeded
   demo realm: one root admin, one reseller, two customers).
4. Call `POST http://localhost:5001/check` with header `X-Api-Key: <key>` → `allow` with the
   resolved plan. Keep calling to exhaust the quota / rate limit → `deny` with reason
   `quota_exceeded` / `rate_limited`.
5. Change the plan's limits in Plans → the next `/check` reflects it within the invalidation
   window (Kafka → Redis), not just at TTL expiry.
6. Open Jaeger `http://localhost:16686` (service `enforcement`): a single trace spans
   `POST /check` → `GET /internal/resolve` (Plans) → `usage.events` publish → Usage `INSERT`.

#### What to pay attention to

- The hot path makes **zero cross-service calls on a cache hit** — latency is bounded by Redis, not
  by Plans.
- Revoking a key or changing a plan **invalidates immediately** via pub/sub, with TTL only as a
  backstop — observe the `metricgate:invalidations` channel.
- Killing Redis mid-demo: `/check` keeps answering (direct resolve), `/health` reports `redis`
  Degraded — the service does not go down.
- Clean Architecture and cross-service isolation are **enforced by tests** (NetArchTest), not just
  documented.

### Included scope

- **Plans** — tenant hierarchy and moves, plan definitions and assignments with parent-ceiling
  validation, API keys (hash-only) with rotation and revocation, outbox → `plans.changes`.
- **Enforcement** — `POST /check`, Redis plan-resolution cache + HTTP fallback, quota counters and
  token-bucket rate limiting, pub/sub + tag-based invalidation, Kafka→Redis bridge, usage-event
  outbox.
- **Usage** — idempotent `usage.events` ingest, monthly-partitioned storage, aggregation worker,
  `plans.changes` hierarchy read model, reports API with subtree authorization.
- **Cross-cutting** — Keycloak OIDC + policy/resource authorization, internal JWT service auth,
  OpenTelemetry tracing, `/health` checks, OpenAPI/Scalar, Docker Compose, GitHub Actions + Azure
  DevOps CI/CD.

### V1 scope boundaries

Deliberately **out of scope** for V1:

- API gateway / reverse-proxy behaviour — Enforcement is a *check service*, not a proxy.
- Real billing integration — overage events are persisted; no payment provider is wired up.
- Multi-region Redis or Kafka replication.
- Kafka schema registry — JSON payloads, versioning by convention ([ADR-007](docs/adrs/007-kafka-topic-design.md)).
- Webhook notifications — reports are pulled.
- Admin frontend — planned as V2 (Angular + TypeScript).

### Links

- [README](README.md) — overview, architecture, quick start
- [Architecture Decision Records](docs/adrs/) — ADR-001 … ADR-009
- [Operational runbook](docs/runbook.md)
- [Benchmark results](docs/benchmarks.md)
- [Failure modes](docs/failure-modes.md) · [Observability](docs/observability.md)
- [V1 scope (EN)](docs/scope-v1-en.md) · [V1 scope (DE)](docs/scope-v1-de.md)
- [Engineering note — AI-assisted development](docs/ai-assisted-development.md)

[1.0.0]: https://github.com/goldbarth/MetricGate/releases/tag/v1.0.0
