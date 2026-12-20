<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/wordmark/metricgate-wordmark-dark.svg">
  <img alt="MetricGate" src="docs/assets/wordmark/metricgate-wordmark-light.svg" width="390">
</picture>

**Tenant-Aware Quota &amp; Rate Limiting**

A tenant-aware quota and rate-limiting backend for SaaS APIs. Three independently deployable .NET services enforce plan limits in real time, persist usage events for billing and audit, and support multi-level tenant hierarchies (root, reseller, customer).

[[application_controller.rb](src/Web/Rails/app/controllers/application_controller.rb)
[Gemfile](src/Web/Rails/Gemfile)
[README.md](src/Web/Rails/README.md)
[test_helper.rb](src/Web/Rails/test/test_helper.rb)![Release](https://img.shields.io/github/v/release/goldbarth/MetricGate?label=release&style=flat-square&labelColor=141718&color=0D6457)](https://github.com/goldbarth/MetricGate/releases/latest)
[![CI](https://img.shields.io/github/actions/workflow/status/goldbarth/MetricGate/ci.yml?branch=main&label=CI&style=flat-square&labelColor=141718)](https://github.com/goldbarth/MetricGate/actions/workflows/ci.yml)
[![Build](https://dev.azure.com/goldbarth/MetricGate/_apis/build/status%2Fgoldbarth.MetricGate?bust=1)](https://dev.azure.com/goldbarth/MetricGate/_build/latest?definitionId=1)
[![ADRs](https://img.shields.io/badge/ADRs-14-1C7F8C?style=flat-square&labelColor=141718)](docs/adrs)
[![License: MIT](https://img.shields.io/badge/license-MIT-1C7F8C?style=flat-square&labelColor=141718)](LICENSE)

![.NET 10](https://img.shields.io/badge/.NET-10-0D6457?style=flat-square&logo=dotnet&logoColor=71E2CA&labelColor=141718)
![PostgreSQL](https://img.shields.io/badge/-PostgreSQL-0D6457?style=flat-square&logo=postgresql&logoColor=71E2CA&labelColor=141718)
![Redis](https://img.shields.io/badge/-Redis-0D6457?style=flat-square&logo=redis&logoColor=71E2CA&labelColor=141718)
![Redpanda](https://img.shields.io/badge/-Redpanda-0D6457?style=flat-square&logo=redpanda&logoColor=71E2CA&labelColor=141718)
![Keycloak](https://img.shields.io/badge/-Keycloak-0D6457?style=flat-square&logo=keycloak&logoColor=71E2CA&labelColor=141718)
![OpenTelemetry](https://img.shields.io/badge/-OpenTelemetry-0D6457?style=flat-square&logo=opentelemetry&logoColor=71E2CA&labelColor=141718)
![Angular](https://img.shields.io/badge/-Angular-0D6457?style=flat-square&logo=angular&logoColor=71E2CA&labelColor=141718)
![Docker](https://img.shields.io/badge/-Docker-0D6457?style=flat-square&logo=docker&logoColor=71E2CA&labelColor=141718)

</div>

> **In progress: Rails frontend.** Ruby on Rails + Hotwire replaces the Angular client and the BFF, with a playful pixel-art UI. Business logic and data stay in the .NET services. The walking skeleton under [`src/Web/Rails`](src/Web/Rails) runs over HTTPS in Compose (profile `rails`) with Redis sessions and OIDC login against Keycloak; see [Running the Rails frontend skeleton](#running-the-rails-frontend-skeleton). See the [implementation plan](docs/plan-rails-frontend-en.md) ([Deutsch](docs/plan-rails-frontend-de.md)).

> **V1:** Backend services with HTTP and Kafka APIs. OpenAPI/Scalar is the primary surface.
> **V2 ([v2.0.0](https://github.com/goldbarth/MetricGate/releases/tag/v2.0.0)):** ASP.NET Core BFF + Angular/TypeScript admin frontend. See [Scope V2](docs/scope-v2-en.md) ([Deutsch](docs/scope-v2-de.md)) and the [V2 issues & milestones](docs/metricgate-v2-issues.md).

---

## Core capabilities

- **Real-time enforcement** — sub-10 ms decision API answering *is this API key allowed to make this call?*
- **Multi-strategy counters** — fixed window for monthly quotas, token bucket (Redis Lua) for short-term rate limits
- **Tenant hierarchy** — resellers manage sub-tenants; plan inheritance and constraint validation across the tree
- **Resource-based authorization** — every operation scoped to the caller's tenant subtree
- **Cache invalidation under cascade** — hierarchy changes invalidate plan resolutions, hierarchy caches, and authorization decisions across an entire sub-tree (tag-based via Redis sets)
- **Event-driven persistence** — usage events flow through Kafka for at-least-once delivery to the Usage service
- **Plan lifecycle operations** — mid-period plan migration, API key rotation with grace period, immediate revocation with cache eviction
- **Idempotent usage ingest** — event-ID dedup window in the Usage service tolerates Kafka redelivery
- **Hot-path latency benchmarks** — BenchmarkDotNet measures p50/p95/p100 for cache hit/miss and sustained throughput; measured p95 on cache hit: **109 µs** (91× below 10 ms target); per-request latency at 50 concurrent: **4 µs** ([details](docs/benchmarks.md))

---

## System architecture

Three services, three PostgreSQL databases, one Redis, one Redpanda cluster (Kafka API), one Keycloak realm. Orchestrated locally via Docker Compose.

```
                    ┌──────────────────────────┐
                    │    API Consumer (ext.)   │
                    └────────────┬─────────────┘
                                 │ API Key
                                 ▼
                    ┌──────────────────────────┐
                    │   Enforcement Service    │  ◄── Redis (counters, plan cache, sessions)
                    │   - Hot-path check API   │
                    │   - Token bucket / win.  │
                    └─────┬──────────────┬─────┘
                          │              │
                  HTTP    │              │  Kafka: usage.events
              (cache miss)│              │
                          ▼              ▼
                    ┌──────────────┐   ┌──────────────────────────┐
                    │    Plans     │   │     Usage Service        │
                    │   Service    │   │   - Event persistence    │
                    │              │   │   - Aggregation worker   │
                    └─────┬────────┘   │   - Reports API (admin)  │
                          │            └──────────────────────────┘
                          │
            Kafka: plans.changes (broadcast)
                          │
                          └─► Enforcement (cache invalidation)
                          └─► Usage       (denormalized lookups)
```

---

## Services

| Service | Responsibility | Profile |
|---|---|---|
| **Plans** | Tenant hierarchy, plans, plan assignments, API keys, lifecycle operations | Low traffic, write-rare, configuration-heavy |
| **Enforcement** | Hot-path check API, counter and rate-limit state in Redis | Latency-critical, read-heavy, horizontally scalable |
| **Usage** | Event persistence, aggregation, reports API | Write-heavy on ingest, query-heavy on reports, append-only |

Each service owns its database. Synchronous communication only on the cache-miss path (Enforcement → Plans). Everything else flows asynchronously via Kafka. Each service follows Clean Architecture internally (Domain, Application, Infrastructure, API) — the domain logic in each service (hierarchy invariants, counter semantics, aggregation rules) justifies layered architecture over a slice-based approach.

---

## Authentication

| Caller | Mechanism | Surface |
|---|---|---|
| External API consumer | API key in header | Enforcement check API |
| Tenant admin | OIDC (Keycloak) → JWT with refresh | Plans admin API, Usage reports API |
| Service-to-service | Internal JWT (or mTLS — see [ADR-009](docs/adrs/009-service-to-service-auth.md)) | Enforcement → Plans on cache miss |

**Policy-based:** role gates (key rotation, reseller creation, plan assignment).
**Resource-based:** custom `IAuthorizationHandler` resolves the caller's tenant subtree at request time and validates resource ownership.
**Rate limiting per tenant:** the same machinery that enforces customer-facing limits also protects the admin APIs.

---

## Caching strategy

| Cache | Purpose | Invalidation |
|---|---|---|
| Plan resolution (Enforcement) | API key → tenant + effective plan + limits | TTL + Pub/Sub on `plans.changes` |
| Quota counters | Fixed-window `INCR` per tenant per period | TTL aligned to window expiry |
| Rate-limit buckets | Token bucket state per tenant | Atomic mutation via Lua script |
| Tenant hierarchy | Resolved parent chains | Tag-based cascade on `TenantHierarchyChanged` |
| Session store | Admin authentication | Standard session TTL |

The non-trivial case is hierarchy cascade: a single `TenantHierarchyChanged` event invalidates plan resolutions, hierarchy caches, and authorization decisions across an entire sub-tree. See [ADR-003](docs/adrs/003-cache-invalidation.md) for the tag-based eviction design.

---

## Tech stack

| Concern | Technology |
|---|---|
| Runtime | .NET 10 |
| API | ASP.NET Core Minimal API |
| ORM | EF Core 10, Npgsql |
| Background jobs | .NET Worker Host (`BackgroundService`) |
| Message broker | Redpanda (Kafka API) |
| Cache / counters / sessions | Redis 8 |
| Auth provider | Keycloak (OIDC) |
| Request dispatch | No mediator — application services injected directly ([ADR-005](docs/adrs/005-mediator-abstraction.md)) |
| Logging | `Microsoft.Extensions.Logging` (structured) |
| Tracing | OpenTelemetry → Jaeger |
| Testing | xUnit, Shouldly, NSubstitute, Testcontainers, BenchmarkDotNet |
| API docs | `Microsoft.AspNetCore.OpenApi` + Scalar UI (`/scalar`) |
| Containers | Docker, Docker Compose |

---

## Architecture decisions

| # | Topic |
|---|---|
| ADR-001 | Tenant hierarchy: adjacency list with bounded depth |
| ADR-002 | Plan inheritance and constraint validation |
| ADR-003 | Cache invalidation: TTL vs. Pub/Sub eviction vs. tag-based cascades |
| ADR-004 | Counter strategy: fixed window plus token bucket |
| ADR-005 | In-house mediator abstraction over MediatR |
| ADR-006 | Service communication: sync HTTP+cache vs. event-driven vs. shared database |
| ADR-007 | Kafka topic design and partitioning |
| ADR-008 | Idempotency for usage events (at-least-once delivery) |
| ADR-009 | Service-to-service authentication: mTLS vs. internal JWT |
| ADR-010 | Frontend authentication (V2): BFF pattern vs. SPA-with-token |
| ADR-011 | Frontend state and data fetching (V2): signals/`httpResource` vs. RxJS |
| ADR-012 | User authorization enforcement at the BFF (V2) |
| ADR-013 | Subtree containment: shared rule, separate application (V2) |
| [ADR-014](docs/adrs/014-rails-frontend.md) | Rails frontend replaces Angular and the BFF |

All ADRs are in [`docs/adrs/`](docs/adrs/).

---

## Out of scope (deliberately)

- API gateway / reverse proxy behavior — Enforcement is a *check service*, not a proxy
- Real billing integration — overage events are produced and persisted; no payment provider wired up
- Multi-region Redis or Kafka replication
- Schema registry for Kafka events — JSON, versioning by convention
- Webhook notifications — reports are pulled
- Full observability stack — OpenTelemetry to Jaeger only (Prometheus/Grafana already demonstrated in [Ingestor](https://github.com/goldbarth/Ingestor))
- Admin frontend: delivered in V2 (BFF + Angular/TypeScript); see [Admin frontend & BFF (V2)](#admin-frontend--bff-v2)

---

## Quick start

**Prerequisites:** [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and [Docker](https://docs.docker.com/get-docker/)

```bash
cp .env.example .env          # required before the first up
docker compose up -d          # builds and starts the full stack (infra + all 3 services)
```

`docker compose up -d` builds each service image from its Dockerfile and starts the whole
stack. Host ports are the `.env` defaults below. To run a single service from source against
the Compose infrastructure instead, e.g. `dotnet run --project src/Plans/Plans.Api` (it listens
on `:5000`, matching the BFF's `PlansClient:BaseUrl`).

In **Development**, `Plans.Api` applies EF migrations and seeds a small realm-aligned tenant
hierarchy (`Root → Acme → Beta`, with the fixed `tenant_id`s the seeded `reseller-acme` /
`customer-beta` users carry) on startup — so a fresh stack is demonstrable without a manual
`dotnet ef database update` or SQL seed. Production applies migrations as an explicit, reviewed
deploy step and never seeds.

| Surface | URL |
|---|---|
| Plans API docs (Scalar) | http://localhost:5000/scalar |
| Enforcement API docs (Scalar) | http://localhost:5001/scalar |
| Usage API docs (Scalar) | http://localhost:5002/scalar |
| Keycloak admin | http://localhost:8080 |
| Jaeger UI | http://localhost:16686 |

A seeded demo realm provides one root admin, one reseller, and two customer tenants for end-to-end manual testing.

### Demo API key (check path)

In **Development**, the Plans seed also provisions a demo plan assigned to the `Beta` customer tenant and
a **demo API key** for it, so the Enforcement check path works out of the box (it lives in the Plans DB,
not the Keycloak realm — API keys are a Plans domain concept). Only the key's SHA-256 hash is stored, as
for any real key. Send it in the `X-Api-Key` header:

```bash
curl -X POST http://localhost:5001/check -H "X-Api-Key: demo-metricgate-key"
# → {"decision":"allow", ... ,"plan":{"name":"Demo Plan", ...},
#    "counters":{"rateLimitTokensRemaining":9.0,"quotaRemaining":999}}
```

On an `allow`, the response also carries a `counters` object with the tenant's remaining budget
**after** this request: `rateLimitTokensRemaining` (tokens left in the token bucket, fractional
because refill is time-based) and `quotaRemaining` (requests left in the monthly quota window).
`deny` responses omit `counters`. The field is additive and nullable, so V1 consumers that ignore
it are unaffected.

> **Dev-only.** `demo-metricgate-key` is a known, seeded credential and is never created outside
> Development — production neither seeds nor ships it.

---

## Admin frontend & BFF (V2)

V2 adds the auth-bearing frontend tier: an ASP.NET Core **BFF** (Backend-for-Frontend) and an **Angular/TypeScript** admin client. It is treated as security surface, not decoration — a reseller admin manages foreign sub-tenants and assigns plans, so the tier carries real reseller rights.

**BFF (`src/Bff`)** — a single Duende.BFF process. It terminates the browser session cookie, holds all OIDC tokens **server-side** (the browser never receives token material), and forwards to the backend services with the Internal-JWT pattern from [ADR-009](docs/adrs/009-service-to-service-auth.md). It serves the built Angular bundle from the same origin, so the frontend has one contract and no CORS. State-changing calls are CSRF-protected by a static `X-CSRF: 1` header. Why a BFF rather than tokens in the browser: [ADR-010](docs/adrs/010-frontend-auth-bff.md). User authorization (role + subtree containment) is enforced **at the BFF** before any forward: [ADR-012](docs/adrs/012-bff-user-authorization.md), [ADR-013](docs/adrs/013-subtree-containment.md).

**Angular admin client (`src/Web/Admin`)** — a zoneless, signal-first Angular 21 app. It renders the tenant hierarchy as a navigable subtree, and the plan surface as definition, assignment, and an inheritance view showing each tenant's limits under its parent ceiling. Data fetching is signal-first with `httpResource`; RxJS is reserved for the one genuinely time-dimensioned feature below. The state/data-fetching split is [ADR-011](docs/adrs/011-frontend-state-data-fetching.md). Backend `ProblemDetails` is parsed into defined form- and field-level UI states, with no silent failures on any error path.

**Demo widget (check path).** The frontend includes an enforcement demo: it fires requests at the Enforcement `/check` API **through the BFF** using the seeded demo key, and renders each decision — allow or deny with its reason — together with the remaining counter state (rate-limit tokens and monthly-quota remainder). A **live history** accumulates results over time and plots the token bucket refilling in the gaps between requests and the fixed window stepping down as it is consumed — the two counter strategies ([ADR-004](docs/adrs/004-counter-strategy.md)) made legible across requests. The demo key is documented under [Demo API key](#demo-api-key-check-path) above; the widget calls it via the BFF so the key stays server-side.

---

## Running the BFF + frontend (V2)

The V1 stack above runs without any of this. The steps here are only needed to exercise the **V2 admin frontend and its login flow** — the BFF, Keycloak OIDC, and the Angular client. They are **one-time local setup** for a reviewer; after the first run they are not repeated.

The BFF holds the OIDC tokens server-side and issues the browser an httpOnly session cookie ([ADR-010](docs/adrs/010-frontend-auth-bff.md)). Two consequences of that design require local setup: the session cookies are `Secure`, so the BFF must be reached over HTTPS even in development; and the OIDC issuer must be identical as seen by the browser and by the BFF container, or token validation fails on an `iss` mismatch.

**One-time setup:**

| # | Step | Why |
|---|---|---|
| 1 | Export and trust a dev cert the container can load (commands below) | The BFF serves HTTPS on `:7003`; without a trusted cert the browser rejects it and the `Secure` session cookies never persist |
| 2 | Add `127.0.0.1 keycloak` to your hosts file (`/etc/hosts`, or `C:\Windows\System32\drivers\etc\hosts`) | The browser and the BFF container must resolve Keycloak under the **same** name (`keycloak:8080`) so the token's `iss` matches what the BFF validates |

Step 1 — export the dev cert to the mounted path, trust it, and make it readable by the container's
non-root user:

```bash
dotnet dev-certs https -ep ~/.aspnet/https/aspnetapp.pfx -p devcert
dotnet dev-certs https --trust
chmod 644 ~/.aspnet/https/aspnetapp.pfx
```

In your `.env`, set `BFF_HTTPS_CERT_PASSWORD=devcert` (matching the password above) and `BFF_PORT=7003`
(it must match the realm's redirect origin — see `.env.example`).

**Then:**

```bash
docker compose --profile v2 up -d   # starts the V1 stack plus the BFF
```

| Surface | URL |
|---|---|
| Admin frontend (via BFF) | https://localhost:7003 |
| BFF health | https://localhost:7003/health |

**Verify the login round-trip:** open `https://localhost:7003`, log in as the seeded reseller against Keycloak, and confirm you land back in the admin shell authenticated. If the browser returns to the login page instead, the session cookie did not survive — check that step 1's cert is trusted and that you reached the BFF over **https**, not http.

> **Two address worlds, kept separate.** Host ports (`:7003` BFF, `:5000`–`:5002` services, `:8080` Keycloak) are for the browser and for running a service from source via `dotnet run`. Service names (`plans-api:8080`, `keycloak:8080`) are for container-to-container traffic inside Compose. The BFF's external origin (`:7003`) governs cookie scope and the Keycloak redirect URIs; the Keycloak issuer (`keycloak:8080`) governs token validation. These are different addresses for different purposes — do not collapse them.

### Running the Rails frontend skeleton

Reuse the dev certificate, the matching `BFF_HTTPS_CERT_PASSWORD` and the `127.0.0.1 keycloak` hosts entry from the setup above.
Add these lines to `.env` for the Rails profile.
The values are the development defaults from the [dev realm seed](infra/keycloak/realm-export.json) (`metricgate-web` client secret)
and the [Plans development settings](src/Plans/Plans.Api/appsettings.Development.json) (`web` issuer key); do not use them outside local development.

```dotenv
WEB_RAILS_PORT=7004
WEB_RAILS_OIDC_CLIENT_SECRET=metricgate-web-secret
WEB_RAILS_INTERNAL_JWT_SECRET=dev-internal-web-key-change-in-production
```

`WEB_RAILS_SECRET_KEY_BASE` must be a random value. Append it with:

```bash
echo "WEB_RAILS_SECRET_KEY_BASE=$(openssl rand -hex 64)" >> .env
```

Compose reads these values when it creates a container; after changing them, recreate the service with `docker compose --profile rails up -d --force-recreate web-rails`.

```bash
docker compose --profile rails up -d --build
curl -kfsS https://localhost:7004/up
```

**Verify the login:** open `https://localhost:7004`, choose **Sign in with Keycloak** and log in as `reseller-acme` (password `reseller_secret`).
The start page shows the user ID, the role `reseller-admin` and the tenant ID.
If the sign-in error page appears, check `docker compose logs web-rails`: `unauthorized_client` means a wrong `WEB_RAILS_OIDC_CLIENT_SECRET`.

**Verify the logout:** choose **Log out** on the start page. Keycloak ends its session and returns you to `https://localhost:7004/`, which redirects to the sign-in page; signing in again asks for the Keycloak password.

Use `docker compose --profile v2 --profile rails up -d` to run both frontends.

---

## Testing

| Project | Scope | Approach |
|---|---|---|
| `Tests.{Plans,Enforcement,Usage}.Unit` | Counter logic, token bucket, hierarchy resolution, authorization handlers | Pure unit tests, no I/O |
| `Tests.{Plans,Enforcement,Usage}.Integration` | Full enforcement path with cache hit/miss, plan change propagation, hierarchy cascade invalidation | Testcontainers (PostgreSQL, Redis, Redpanda) |
| `Tests.Architecture` | Service boundary rules, no cross-service code dependencies, Clean Architecture layer rules | NetArchTest |
| `Benchmarks.Enforcement` | Hot-path latency (cache hit / cache miss) and sustained throughput (1/10/50 concurrent) | BenchmarkDotNet — see [docs/benchmarks.md](docs/benchmarks.md) |

```bash
dotnet test MetricGate.slnx -c Release
```

---

## CI/CD

MetricGate uses a two-stage pipeline split across GitHub Actions and Azure DevOps.

**GitHub Actions** runs on every push and pull request to `main`, as two parallel jobs that
each build the solution once (no separate build job); a `concurrency` group cancels superseded
in-flight runs:
- Unit & architecture tests — Plans, Enforcement, Usage unit suites + architecture rules
- Integration tests (Testcontainers) — Plans, Enforcement, Usage integration suites

**Azure DevOps** is triggered manually via `workflow_dispatch` after the GitHub Actions jobs pass — never on automatic pushes:
- Docker build (Buildx, multi-stage SDK → ASP.NET runtime) for Plans and Enforcement, with a registry-backed layer cache
- Push to GitHub Container Registry (`ghcr.io/goldbarth/metricgate`)
- Deploy to Azure Container Apps (`rg-goldbarth-dev`) — requires manual approval gate

```
Push to main
    └─► GitHub Actions: unit & architecture tests  ┐ (parallel, each builds once)
                        integration tests          ┘

Manual dispatch (when ready to deploy)
    └─► GitHub Actions: trigger Azure DevOps
            └─► Azure DevOps: buildx (cache) → ghcr.io push → approval gate → container apps deploy
```

Images are tagged with both the Git SHA (`Build.BuildId`) for traceability and `latest` for convenience. Container Apps scale to zero replicas when idle (`min-replicas: 0`).

---

## Effort accounting

The scope and issue docs no longer carry calendar time estimates. AI-assisted development made them meaningless — a planned "two-week phase" routinely landed in a single focused session. This note records measured effort instead.

| | Estimate | Basis |
|---|---|---|
| Without AI — mid-level dev (~2 yr), unaided | ~350–550 h | ~60 issues at a mid-level solo pace, **plus** learning overhead on the distributed-systems patterns (outbox, idempotency, invalidation cascades, recursive-CTE hierarchy, trace propagation) a dev ~2 years in researches rather than knows cold |
| With AI assistance (measured) | ~38 h focused | commit-timestamp deltas across 10 working sessions |
| Speedup | ~9–14× | raw build time **and** knowledge access — see note |

**How the measured number is derived:** ~38 focused hours is the sum of first-to-last commit spans per working day (breaks included) — a *proxy* for active time, not tracked hours. Calendar span was ~4 weeks (2026-05-05 → 06-02), part-time: development was interleaved with job applications, company research, and coursework, so wall-clock weeks say nothing about effort.

**The trade-off.** The speedup is *raw build time, not learning time*. Generating low-level implementations quickly means less hands-on repetition of the wiring-level technical depth — the muscle you build by typing it yourself. The compensating effort shifts upward: more time goes into understanding and validating design patterns and high-level architecture — reading generated code critically, writing the ADRs, and owning the system-design decisions rather than the keystroke-level ones. Part of the gain is also knowledge access: the assistant surfaced idiomatic patterns at the point of need, so the honest reading is that some of the speedup is compressed *learning* time, not just compressed keystrokes. AI compresses the *typing*, not the *thinking*; the engineering value moved from low-level implementation toward architecture and review.

Full evaluation, per-session measurement, and trade-off rationale: [Engineering Note — AI-Assisted Development](docs/ai-assisted-development.md).

---

## Documentation

- [Scope V1 (English)](docs/scope-v1-en.md)
- [Scope V1 (Deutsch)](docs/scope-v1-de.md)
- [Scope V2 (English)](docs/scope-v2-en.md)
- [Scope V2 (Deutsch)](docs/scope-v2-de.md)
- [V2 Issues & Milestones](docs/metricgate-v2-issues.md)
- [Rails frontend: implementation plan (English)](docs/plan-rails-frontend-en.md)
- [Rails frontend: implementation plan (Deutsch)](docs/plan-rails-frontend-de.md)
- [Architecture Decision Records](docs/adrs/)
- [Benchmark results](docs/benchmarks.md)
- [Operational runbook](docs/runbook.md)
- [Engineering Note — AI-Assisted Development](docs/ai-assisted-development.md)

---

## License

[MIT](LICENSE)
