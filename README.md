<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/wordmark/metricgate-wordmark-dark.svg">
  <img alt="MetricGate" src="docs/assets/wordmark/metricgate-wordmark-light.svg" width="390">
</picture>

**Plan limits for SaaS APIs, enforced in real time across tenant hierarchies.**

[![Release](https://img.shields.io/github/v/release/goldbarth/MetricGate?label=release&style=flat-square&labelColor=141718&color=0D6457)](https://github.com/goldbarth/MetricGate/releases/latest)
[![CI](https://img.shields.io/github/actions/workflow/status/goldbarth/MetricGate/ci.yml?branch=main&label=CI&style=flat-square&labelColor=141718)](https://github.com/goldbarth/MetricGate/actions/workflows/ci.yml)
[![ADRs](https://img.shields.io/badge/ADRs-14-1C7F8C?style=flat-square&labelColor=141718)](docs/adrs)
[![License: MIT](https://img.shields.io/badge/license-MIT-1C7F8C?style=flat-square&labelColor=141718)](LICENSE)

![.NET 10](https://img.shields.io/badge/.NET-10-0D6457?style=flat-square&logo=dotnet&logoColor=71E2CA&labelColor=141718)
![PostgreSQL](https://img.shields.io/badge/-PostgreSQL-0D6457?style=flat-square&logo=postgresql&logoColor=71E2CA&labelColor=141718)
![Redis](https://img.shields.io/badge/-Redis-0D6457?style=flat-square&logo=redis&logoColor=71E2CA&labelColor=141718)
![Redpanda](https://img.shields.io/badge/-Redpanda-0D6457?style=flat-square&logo=redpanda&logoColor=71E2CA&labelColor=141718)
![Keycloak](https://img.shields.io/badge/-Keycloak-0D6457?style=flat-square&logo=keycloak&logoColor=71E2CA&labelColor=141718)
![OpenTelemetry](https://img.shields.io/badge/-OpenTelemetry-0D6457?style=flat-square&logo=opentelemetry&logoColor=71E2CA&labelColor=141718)
![Ruby on Rails](https://img.shields.io/badge/-Rails-0D6457?style=flat-square&logo=rubyonrails&logoColor=71E2CA&labelColor=141718)
![Docker](https://img.shields.io/badge/-Docker-0D6457?style=flat-square&logo=docker&logoColor=71E2CA&labelColor=141718)

**English** · [Deutsch](README.de.md)

</div>

You sell your API in plans: so many calls per month, so many per second.
MetricGate decides on every call whether it is still within the caller's plan, and answers before your API does any work.
Every decision on an active key, allowed or denied, becomes a usage event for billing and audit.
Resellers manage their own customers and pass plans down to them, and no customer's limit can exceed its reseller's.

Three independently deployable .NET services do the work: Enforcement answers, Plans holds tenants, plans and keys, and Usage records what was consumed.

---

## One check, one answer

Your API sends the caller's key to MetricGate before it serves the request.
MetricGate answers `allow` or `deny`, and on `allow` it tells you how much budget is left.

```bash
curl -X POST http://localhost:5001/check -H "X-Api-Key: demo-metricgate-key"
```

```json
{
  "decision": "allow",
  "plan": { "name": "Demo Plan" },
  "counters": { "rateLimitTokensRemaining": 9.0, "quotaRemaining": 999 }
}
```

A `deny` names its reason: `rate_limited`, `quota_exceeded`, `revoked_key` or `unknown_key`.

**109 µs** p95 on a cache hit, against a target of 10 ms.
[Benchmarks](docs/benchmarks.md)

---

## What MetricGate does

| Enforce | Organize tenants | Account for usage |
|---|---|---|
| Allow or deny in microseconds, from a Redis cache | Root, reseller, customer: resellers manage their own customers | Every decision on an active key becomes a usage event on Kafka |
| Monthly quotas as fixed windows, short bursts capped by a token bucket | Plans pass down the tree; a customer's limit never exceeds its reseller's | Redelivered events are counted once |
| Revoke a key and it stops working at once; rotate it with a grace period | Every admin action is scoped to the caller's own subtree | Plans can change in the middle of a billing period |

Each column has its own service, and each service owns its PostgreSQL database.
The details are under [Under the hood](#under-the-hood).

### The hard cases

| When ... | MetricGate ... |
|---|---|
| a reseller moves a customer to another branch | clears plan resolutions, hierarchy caches and authorization decisions for the whole subtree ([ADR-003](docs/adrs/003-cache-invalidation.md)) |
| a key leaks and is revoked | evicts it from the cache; the next check is denied |
| Kafka delivers a usage event twice | counts it once, deduplicated by event ID ([ADR-008](docs/adrs/008-idempotency-usage-events.md)) |
| Kafka is unreachable | keeps answering and buffers usage events in an outbox until Kafka is back |
| the Plans service is down | keeps answering from the cached plan and extends its lifetime ([failure modes](docs/failure-modes.md)) |

---

## How it fits together

```mermaid
flowchart LR
    Consumer["Your SaaS API"] -->|"check with API key"| Enf["Enforcement<br/>allow or deny"]
    Enf <-->|"counters, plan cache"| Redis[("Redis")]
    Enf -.->|"cache miss"| Plans["Plans<br/>tenants, plans, keys"]
    Enf -->|"usage.events"| Kafka{{"Redpanda<br/>Kafka API"}}
    Plans -->|"plans.changes"| Kafka
    Kafka -->|"usage.events, plans.changes"| Usage["Usage<br/>events, reports"]
    Kafka -.->|"plans.changes"| Enf
    Admin["Admin UI<br/>Rails, in progress"] --> Plans
    Admin --> Usage
    Admin -.->|"login"| Keycloak["Keycloak<br/>OIDC"]

    classDef svc fill:#0d6457,stroke:#71e2ca,color:#f5f5f5
    classDef infra fill:#0e3c36,stroke:#397d6e,color:#f5f5f5
    classDef ext fill:#141718,stroke:#71e2ca,color:#71e2ca
    class Enf,Plans,Usage svc
    class Redis,Kafka,Keycloak infra
    class Consumer,Admin ext
```

1. Your API asks Enforcement on every call.
   Enforcement answers from Redis and asks Plans over HTTP only when a key is not cached yet.
2. Every decision on an active key goes to Kafka as a usage event, and Usage stores and aggregates it.
3. When a plan, key or tenant changes, Plans publishes the change.
   Enforcement drops the affected cache entries, and Usage updates its lookups.
4. The admin UI talks to Plans and Usage, never to the databases.

Locally, Docker Compose runs all of it: three services, three PostgreSQL databases, one Redis, one Redpanda cluster and one Keycloak realm.

---

## Status

The backend is complete: enforcement, plans, usage, hardening and benchmarks.
[v2.0.0](https://github.com/goldbarth/MetricGate/releases/tag/v2.0.0) added an Angular admin client behind an ASP.NET Core BFF.

**In progress:** a Ruby on Rails and Hotwire admin UI with a playful pixel-art look replaces the Angular client and the BFF ([ADR-014](docs/adrs/014-rails-frontend.md)).
Business logic and data stay in the .NET services.
Login over OIDC, server-side sessions and the authorization policies work; the design system is being built.
[Implementation plan](docs/plan-rails-frontend-en.md) ([Deutsch](docs/plan-rails-frontend-de.md))

<details>
<summary>Rails milestones</summary>

| Milestone | Scope | Status |
|---|---|---|
| [M12](https://github.com/goldbarth/MetricGate/milestone/12) | Decision and contracts: ADR-014, OpenAPI specs, drift check | ☑ Done |
| [M13](https://github.com/goldbarth/MetricGate/milestone/13) | Backend preparation: issuer `web`, per-issuer keys, Keycloak client | ☑ Done |
| [M14](https://github.com/goldbarth/MetricGate/milestone/14) | Walking skeleton: Rails app, Compose, OIDC session, service clients, CI | ☑ Done |
| [M15](https://github.com/goldbarth/MetricGate/milestone/15) | Authorization: containment rule, Pundit policies, parity with the BFF tests | ◐ In progress |
| [M16](https://github.com/goldbarth/MetricGate/milestone/16) | Pixel-art design system: tokens, themes, fonts, sprites, components | ◐ In progress |
| [M17](https://github.com/goldbarth/MetricGate/milestone/17) | Functional parity: eight features and a Compose integration job | ☐ Open |
| [M18](https://github.com/goldbarth/MetricGate/milestone/18) | Cutover: remove Angular and the BFF | ☐ Open |
| [M19](https://github.com/goldbarth/MetricGate/milestone/19) | Usage statistics: usage report and SVG charts | ☐ Open |

</details>

The V2 frontend stays in the repository until the cutover: [V2 admin frontend and BFF](docs/v2-bff-angular.md).

---

## Try it

**Prerequisites:** [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and [Docker](https://docs.docker.com/get-docker/)

```bash
cp .env.example .env          # required before the first up
docker compose up -d          # builds and starts the full stack (infra + all 3 services)
```

`docker compose up -d` builds each service image from its Dockerfile and starts the whole stack.
Host ports are the `.env` defaults below.
To run a single service from source against the Compose infrastructure instead, use for example `dotnet run --project src/Plans/Plans.Api` (it listens on `:5000`).

In **Development**, `Plans.Api` applies EF migrations and seeds a small realm-aligned tenant hierarchy (`Root → Acme → Beta`, with the fixed `tenant_id`s the seeded `reseller-acme` and `customer-beta` users carry) on startup.
A fresh stack is demonstrable without a manual `dotnet ef database update` or SQL seed.
Production applies migrations as an explicit, reviewed deploy step and never seeds.

| Surface | URL |
|---|---|
| Plans API docs (Scalar) | http://localhost:5000/scalar |
| Enforcement API docs (Scalar) | http://localhost:5001/scalar |
| Usage API docs (Scalar) | http://localhost:5002/scalar |
| Keycloak admin | http://localhost:8080 |
| Jaeger UI | http://localhost:16686 |

A seeded demo realm provides one root admin, one reseller, and two customer tenants for end-to-end manual testing.

### Demo API key (check path)

In **Development**, the Plans seed also provisions a demo plan assigned to the `Beta` customer tenant and a **demo API key** for it, so the Enforcement check path works out of the box.
The key lives in the Plans database, not the Keycloak realm, because API keys are a Plans domain concept.
Only the key's SHA-256 hash is stored, as for any real key.
Send it in the `X-Api-Key` header:

```bash
curl -X POST http://localhost:5001/check -H "X-Api-Key: demo-metricgate-key"
# → {"decision":"allow", ... ,"plan":{"name":"Demo Plan", ...},
#    "counters":{"rateLimitTokensRemaining":9.0,"quotaRemaining":999}}
```

On an `allow`, the response also carries a `counters` object with the tenant's remaining budget **after** this request.
`rateLimitTokensRemaining` is the number of tokens left in the token bucket, fractional because refill is time-based.
`quotaRemaining` is the number of requests left in the monthly quota window.
`deny` responses omit `counters`.
The field is additive and nullable, so V1 consumers that ignore it are unaffected.

> **Dev-only.** `demo-metricgate-key` is a known, seeded credential and is never created outside Development.
> Production neither seeds nor ships it.

### Running the Rails frontend

The Rails frontend runs over HTTPS with `Secure` session cookies, and the browser and the container must see the same Keycloak issuer.
That needs one-time local setup.

Export a dev certificate to the path Compose mounts, trust it, and make it readable by the container's non-root user:

```bash
dotnet dev-certs https -ep ~/.aspnet/https/aspnetapp.pfx -p devcert
dotnet dev-certs https --trust
chmod 644 ~/.aspnet/https/aspnetapp.pfx
```

Set `BFF_HTTPS_CERT_PASSWORD=devcert` in `.env`; the Rails container reads the certificate password from it.
Add `127.0.0.1 keycloak` to your hosts file (`/etc/hosts`, or `C:\Windows\System32\drivers\etc\hosts`), so the browser and the container resolve Keycloak under the same name (`keycloak:8080`) and the token's `iss` matches.

Add these lines to `.env` for the Rails profile.
The values are the development defaults from the [dev realm seed](infra/keycloak/realm-export.json) (`metricgate-web` client secret) and the [Plans development settings](src/Plans/Plans.Api/appsettings.Development.json) (`web` issuer key); do not use them outside local development.

```dotenv
WEB_RAILS_PORT=7004
WEB_RAILS_OIDC_CLIENT_SECRET=metricgate-web-secret
WEB_RAILS_INTERNAL_JWT_SECRET=dev-internal-web-key-change-in-production
```

`WEB_RAILS_SECRET_KEY_BASE` must be a random value.
Append it with:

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

**Verify the logout:** choose **Log out** on the start page.
Keycloak ends its session and returns you to `https://localhost:7004/`, which redirects to the sign-in page; signing in again asks for the Keycloak password.

More on the Rails app, its settings and its checks: [Rails README](src/Web/Rails/README.md).

---

## Under the hood

### Services

| Service | Responsibility | Profile |
|---|---|---|
| **Plans** | Tenant hierarchy, plans, plan assignments, API keys, lifecycle operations | Low traffic, write-rare, configuration-heavy |
| **Enforcement** | Hot-path check API, counter and rate-limit state in Redis | Latency-critical, read-heavy, horizontally scalable |
| **Usage** | Event persistence, aggregation, reports API | Write-heavy on ingest, query-heavy on reports, append-only |

Each service owns its database.
Synchronous communication happens only on the cache-miss path (Enforcement → Plans); everything else flows asynchronously via Kafka.
Each service follows Clean Architecture internally (Domain, Application, Infrastructure, API).
The domain logic in each service (hierarchy invariants, counter semantics, aggregation rules) justifies layered architecture over a slice-based approach.

### Authentication

| Caller | Mechanism | Surface |
|---|---|---|
| External API consumer | API key in header | Enforcement check API |
| Tenant admin | OIDC (Keycloak), tokens held server-side by the frontend | Plans admin API, Usage reports API |
| Service-to-service | Internal JWT ([ADR-009](docs/adrs/009-service-to-service-auth.md)) | Enforcement → Plans on cache miss, frontend → Plans and Usage |

**Policy-based:** role gates (key rotation, reseller creation, plan assignment).
**Resource-based:** a custom `IAuthorizationHandler` resolves the caller's tenant subtree at request time and validates resource ownership.
**Rate limiting per tenant:** the same machinery that enforces customer-facing limits also protects the admin APIs.

### Caching strategy

| Cache | Purpose | Invalidation |
|---|---|---|
| Plan resolution (Enforcement) | API key → tenant + effective plan + limits | TTL + Pub/Sub on `plans.changes` |
| Quota counters | Fixed-window `INCR` per tenant per period | TTL aligned to window expiry |
| Rate-limit buckets | Token bucket state per tenant | Atomic mutation via Lua script |
| Tenant hierarchy | Resolved parent chains | Tag-based cascade on `TenantHierarchyChanged` |
| Session store | Admin authentication | Standard session TTL |

The non-trivial case is hierarchy cascade: a single `TenantHierarchyChanged` event invalidates plan resolutions, hierarchy caches, and authorization decisions across an entire subtree.
See [ADR-003](docs/adrs/003-cache-invalidation.md) for the tag-based eviction design.

### Hot-path latency

BenchmarkDotNet measures p50, p95 and p100 for cache hit, cache miss and sustained throughput.
Measured p95 on a cache hit is **109 µs**, 91× below the 10 ms target.
At 50 concurrent callers, per-request latency is **4 µs**.
[Details](docs/benchmarks.md)

### Tech stack

| Concern | Technology |
|---|---|
| Runtime | .NET 10 |
| API | ASP.NET Core Minimal API |
| ORM | EF Core 10, Npgsql |
| Background jobs | .NET Worker Host (`BackgroundService`) |
| Message broker | Redpanda (Kafka API) |
| Cache / counters / sessions | Redis 8 |
| Auth provider | Keycloak (OIDC) |
| Request dispatch | No mediator; application services injected directly ([ADR-005](docs/adrs/005-mediator-abstraction.md)) |
| Admin frontend | Ruby on Rails, Hotwire (in progress, replaces Angular and the BFF) |
| Logging | `Microsoft.Extensions.Logging` (structured) |
| Tracing | OpenTelemetry → Jaeger |
| Testing | xUnit, Shouldly, NSubstitute, Testcontainers, BenchmarkDotNet |
| API docs | `Microsoft.AspNetCore.OpenApi` + Scalar UI (`/scalar`) |
| Containers | Docker, Docker Compose |

### Architecture decisions

Every decision that was not obvious is written down as an ADR.

| ADR | Decision | In short |
|---|---|---|
| [001](docs/adrs/001-tenant-hierarchy.md) | Tenant hierarchy | Adjacency list, at most three levels |
| [002](docs/adrs/002-plan-inheritance.md) | Plan inheritance | A child's limits stay within its parent's; counters only at the consuming tenant |
| [003](docs/adrs/003-cache-invalidation.md) | Cache invalidation | TTL, Pub/Sub eviction and tag-based cascades, each where it fits |
| [004](docs/adrs/004-counter-strategy.md) | Counter strategy | Fixed window for quotas, token bucket for rate limits, both checked on every call |
| [005](docs/adrs/005-mediator-abstraction.md) | No mediator | Application services injected directly, no MediatR |
| [006](docs/adrs/006-service-communication.md) | Service communication | HTTP only on the cache miss, Kafka for all state propagation |
| [007](docs/adrs/007-kafka-topic-design.md) | Kafka topics | Topic design and partitioning for `plans.changes` and `usage.events` |
| [008](docs/adrs/008-idempotency-usage-events.md) | Idempotent usage events | Producer-assigned event ID, deduplicated on ingest |
| [009](docs/adrs/009-service-to-service-auth.md) | Service-to-service auth | Internal JWT instead of mTLS |
| [010](docs/adrs/010-frontend-auth-bff.md) | Frontend auth (V2) | BFF holds the tokens; the browser only gets a session cookie |
| [011](docs/adrs/011-frontend-state-data-fetching.md) | Frontend state (V2) | Signals and `httpResource`; RxJS only for time-based state |
| [012](docs/adrs/012-bff-user-authorization.md) | User authorization (V2) | Enforced at the BFF; Plans keeps service identity only |
| [013](docs/adrs/013-subtree-containment.md) | Subtree containment | One shared containment rule, applied separately per path |
| [014](docs/adrs/014-rails-frontend.md) | Rails frontend | Rails and Hotwire replace Angular and the BFF |

### Out of scope (deliberately)

- API gateway or reverse proxy behavior: Enforcement is a *check service*, not a proxy.
- Real billing integration: overage events are produced and persisted; no payment provider is wired up.
- Multi-region Redis or Kafka replication.
- Schema registry for Kafka events: JSON, versioned by convention.
- Webhook notifications: reports are pulled.
- Full observability stack: OpenTelemetry to Jaeger only (Prometheus and Grafana are already demonstrated in [Ingestor](https://github.com/goldbarth/Ingestor)).

---

## Development

### Testing

| Project | Scope | Approach |
|---|---|---|
| `Tests.{Plans,Enforcement,Usage}.Unit` | Counter logic, token bucket, hierarchy resolution, authorization handlers | Pure unit tests, no I/O |
| `Tests.{Plans,Enforcement,Usage}.Integration` | Full enforcement path with cache hit/miss, plan change propagation, hierarchy cascade invalidation | Testcontainers (PostgreSQL, Redis, Redpanda) |
| `Tests.Architecture` | Service boundary rules, no cross-service code dependencies, Clean Architecture layer rules | NetArchTest |
| `Benchmarks.Enforcement` | Hot-path latency (cache hit / cache miss) and sustained throughput (1/10/50 concurrent) | BenchmarkDotNet, see [docs/benchmarks.md](docs/benchmarks.md) |

```bash
dotnet test MetricGate.slnx -c Release
```

The Rails app has its own checks: [Rails README](src/Web/Rails/README.md#checks).

### CI/CD

GitHub Actions runs [`ci.yml`](.github/workflows/ci.yml) on every push and pull request to `main`.
A `concurrency` group cancels superseded in-flight runs.
The workflow builds and tests only; it publishes no images and deploys nothing.

A `changes` job detects which parts of the repository changed, and each test job runs only when its paths are affected.
A change to `ci.yml` itself runs every job.

| Job | Runs when | What it checks |
|---|---|---|
| Unit & Architecture Tests | Backend services, `tests/` or shared build files change | Plans, Enforcement, Usage unit suites and architecture rules |
| Integration Tests | Same as above | Plans, Enforcement, Usage integration suites (Testcontainers) |
| BFF Build & Test | `src/Bff/`, its tests or shared build files change | BFF build and test projects |
| OpenAPI Contract Drift | Plans, Enforcement or Usage sources, `contracts/openapi/` or shared build files change | Regenerated OpenAPI specs match the committed contracts |
| Harness & Maintainability Gates | `harness/`, any C# source or build input changes | Harness self-tests and the maintainability gates |
| Rails Lint, Security, Tests & Docker Build | `src/Web/Rails/` or the BFF authorization tests it mirrors change | Rubocop, Brakeman, bundler-audit, Rails unit and system tests, Docker image build |

```
Push / pull request to main
    └─► changes ─┬─► unit & architecture tests ┐
                 ├─► integration tests         │
                 ├─► BFF build & test          │ (each only when its paths changed)
                 ├─► OpenAPI contract drift    ├─► CI Gate
                 ├─► harness & maintainability │
                 └─► Rails checks              ┘
```

`ci-gate` (CI Gate) always runs and is the single required status check.
It fails if any job that ran failed or was cancelled; skipped jobs count as passing.

### Effort accounting

The scope and issue docs no longer carry calendar time estimates.
AI-assisted development made them meaningless: a planned "two-week phase" routinely landed in a single focused session.
This note records measured effort instead.

| | Estimate | Basis |
|---|---|---|
| Without AI: mid-level dev (~2 yr), unaided | ~350-550 h | ~60 issues at a mid-level solo pace, **plus** learning overhead on the distributed-systems patterns (outbox, idempotency, invalidation cascades, recursive-CTE hierarchy, trace propagation) a dev ~2 years in researches rather than knows cold |
| With AI assistance (measured) | ~38 h focused | commit-timestamp deltas across 10 working sessions |
| Speedup | ~9-14× | raw build time **and** knowledge access, see note |

**How the measured number is derived:** ~38 focused hours is the sum of first-to-last commit spans per working day (breaks included).
It is a *proxy* for active time, not tracked hours.
Calendar span was ~4 weeks (2026-05-05 → 06-02), part-time: development was interleaved with job applications, company research, and coursework, so wall-clock weeks say nothing about effort.

**The trade-off.**
The speedup is *raw build time, not learning time*.
Generating low-level implementations quickly means less hands-on repetition of the wiring-level technical depth, the muscle you build by typing it yourself.
The compensating effort shifts upward: more time goes into understanding and validating design patterns and high-level architecture, reading generated code critically, writing the ADRs, and owning the system-design decisions rather than the keystroke-level ones.
Part of the gain is also knowledge access: the assistant surfaced idiomatic patterns at the point of need, so the honest reading is that some of the speedup is compressed *learning* time, not just compressed keystrokes.
AI compresses the *typing*, not the *thinking*; the engineering value moved from low-level implementation toward architecture and review.

Full evaluation, per-session measurement, and trade-off rationale: [Engineering Note: AI-Assisted Development](docs/ai-assisted-development.md).

### Documentation

- [Scope V1 (English)](docs/scope-v1-en.md)
- [Scope V1 (Deutsch)](docs/scope-v1-de.md)
- [Scope V2 (English)](docs/scope-v2-en.md)
- [Scope V2 (Deutsch)](docs/scope-v2-de.md)
- [V2 Issues & Milestones](docs/metricgate-v2-issues.md)
- [V2 admin frontend and BFF](docs/v2-bff-angular.md)
- [Rails frontend: implementation plan (English)](docs/plan-rails-frontend-en.md)
- [Rails frontend: implementation plan (Deutsch)](docs/plan-rails-frontend-de.md)
- [Architecture Decision Records](docs/adrs/)
- [Benchmark results](docs/benchmarks.md)
- [Failure modes](docs/failure-modes.md)
- [Operational runbook](docs/runbook.md)
- [Engineering Note: AI-Assisted Development](docs/ai-assisted-development.md)

---

## License

[MIT](LICENSE)
