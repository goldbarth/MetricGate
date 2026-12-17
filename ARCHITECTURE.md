# Architecture

## System Boundaries

MetricGate consists of three independently deployable
.NET backend services.

- Plans owns tenant hierarchies, plans, plan assignments,
  API keys, and their lifecycle.
- Enforcement owns quota and rate-limit decisions,
  counters, and the publication of usage events.
- Usage owns usage-event persistence, aggregation,
  and reporting.

Each service owns its database and domain model.

## Service Isolation

Backend services must not reference another service's
assemblies or directly access another service's database.

Cross-service communication occurs exclusively through
defined HTTP and Kafka contracts.

- Enforcement -> Plans: synchronous plan resolution
  on cache miss or stale-entry refresh.
- Plans -> Enforcement: plan and hierarchy change events.
- Plans -> Usage: plan and hierarchy change events.
- Enforcement -> Usage: usage events.

Do not introduce additional synchronous dependencies
without an accepted ADR.

Reference: docs/adrs/006-service-communication.md

## Internal Architecture

Each backend service follows Clean Architecture.

- Domain: business rules, entities, and invariants.
- Application: use-case orchestration and abstractions.
- Infrastructure: persistence, messaging, and external
  implementations.
- API: transport, authentication, and composition root.
- Contracts: transport DTOs and event contracts.

Dependencies point inward.

Domain and Contracts must not depend on other service
layers. Application must not depend on Infrastructure
or API. Infrastructure must not depend on API.

Use direct application-service injection.
Do not introduce a mediator abstraction.

Reference: docs/adrs/005-mediator-abstraction.md

## Domain Invariants

- Tenant hierarchies must remain acyclic and respect
  the maximum depth of three.
- Child plan limits must not exceed parent plan limits.
- Aggregate overbooking produces a warning and an audit
  event rather than blocking the assignment.
- Enforcement counters belong to the consumed tenant
  and must not mutate ancestor counters.

References: ADR-001, ADR-002, ADR-004.

## Event Consistency

Use transactional outbox mechanisms for durable
event publication.

Consumers must tolerate at-least-once delivery.

Preserve event identities across publication retries.
Usage-event persistence must be idempotent.

Preserve tenant-based Kafka partitioning and established
event-versioning semantics.

References: ADR-007, ADR-008.

## Enforcement Hot Path

Use Redis for quota counters, rate-limit buckets,
and cached plan resolutions.

Preserve atomic counter operations and established
cache-invalidation semantics.

Avoid introducing synchronous dependencies into the
cache-hit path.

The enforcement performance target is below 10 ms p95.

References: ADR-003, ADR-004, docs/benchmarks.md.

## Presentation and Trust Boundaries

### Current Architecture

The Angular frontend communicates through the
ASP.NET Core BFF.

The BFF owns browser sessions, server-side token
management, and user authorization on the BFF path.

### Target Architecture

Rails and Hotwire replace Angular and the ASP.NET Core
BFF in accordance with the Rails migration plan.

Rails owns:

- Presentation and interaction.
- API orchestration.
- Session management.
- User authorization on the Rails admin path.

Rails must not own business data or duplicate backend
domain logic.

OIDC tokens remain server-side.
Service identity and user identity remain separate.

Authorization must be enforced before forwarding
protected operations to backend services.

Use a shared, pure subtree-containment predicate,
with separate data acquisition and application
for read and mutation authorization.

The existing frontend remains available until the
documented migration acceptance criteria are satisfied.

References: ADR-010, ADR-012, ADR-013,
docs/plan-rails-frontend-en.md.

## Architecture Enforcement

Existing mechanical enforcement:

- Clean Architecture layer dependency tests.
- Cross-service assembly isolation tests.

Location: tests/Architecture/Tests.Architecture/

Additional architecture rules must be translated into
automated checks where technically feasible.

Changes to established architectural decisions require
an accepted ADR.