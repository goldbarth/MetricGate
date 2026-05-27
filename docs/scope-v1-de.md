# Scope V1 — MetricGate: Tenant-aware Quota and Rate-Limiting Backend

## Kernziel

Ein Backend-System, das API-Verbrauch von SaaS-Tenants in Echtzeit kontrolliert: Pläne durchsetzen, Rate-Limits erzwingen, Verbrauch persistieren, Mehrebenen-Tenant-Hierarchien (Reseller-Modell) unterstützen. Drei eigenständige Services kommunizieren über HTTP und Kafka, jeder Service besitzt seine eigene Datenbank.

## Fachlicher Kontext

Eine fiktive SaaS-Plattform, die ihren Kunden API-Zugang gegen monatliche Pläne verkauft. Die Plattform unterstützt ein Reseller-Modell: Ein Reseller kauft ein großes Kontingent ein und verteilt es an seine eigenen Endkunden weiter — analog zu Stripe Connect, AWS Organizations oder Microsoft CSP.

Die fachliche Komplexität entsteht nicht aus der Domäne selbst, sondern aus den Constraints zwischen den Tenants: Hierarchie-Validierung, Plan-Vererbung, Cache-Invalidation bei Hierarchie-Änderungen, Authorization über Subtrees hinweg.

> Der fachliche Kontext ist absichtlich realitätsnah, aber nicht ausgeschmückt. Der Wert liegt in der technischen Architektur: Service-Trennung, Hot-Path-Latenz, Cache-Strategien, Authorization-Logik unter Hierarchie.

---

## Pflichtfunktionen

### Tenant- und Plan-Verwaltung (Plans Service)

- Tenant-CRUD mit Hierarchie-Validierung (Root → Reseller → SubReseller → Customer)
- Plan-Definition (Limits pro Periode, Rate-Limit-Capacity, Refill-Rate)
- Plan-Zuweisung an Tenant mit Per-Tenant-Ceiling-Check
- Aggregat-Overbooking erlaubt mit Audit-Event und Warnung (siehe ADR-002)
- Tenant umhängen (Move-Operation) mit erneuter Constraint-Validierung
- API-Key-Erstellung pro Tenant
- API-Key-Rotation mit konfigurierbarer Grace-Period
- API-Key-Revoke mit sofortiger Cache-Invalidation

### Echtzeit-Enforcement (Enforcement Service)

- Check-API: `POST /check` mit API-Key im Header, antwortet `Allow` / `Deny` plus Begründung
- Plan-Resolution aus Redis-Cache (TTL + Pub/Sub-Invalidation)
- Fixed-Window-Counter für Plan-Quotas (Monat, Tag, Stunde)
- Token-Bucket via Lua-Script für Rate-Limits (Sekunden-/Minutenebene)
- Reihenfolge: Rate-Limit zuerst, dann Quota
- Counter-Rollback bei Quota-Deny nach Rate-Limit-Pass
- Sub-10ms p95-Latenzziel auf Cache-Hit

### Verbrauchs-Persistierung (Usage Service)

- Konsumiert `usage.events` aus Kafka
- Idempotente Persistierung (Event-ID + Dedup-Window)
- Aggregations-Worker: monatliche, tägliche, stündliche Summen
- Reports-API mit Tenant-Subtree-Authorization (Reseller sieht eigene und Sub-Tenant-Verbräuche)

### Authentifizierung und Authorization

- API-Konsumenten: API-Key im Header
- Tenant-Admins: OIDC via Keycloak → JWT mit Refresh-Tokens
- Service-zu-Service: Internal JWT (oder mTLS, Entscheidung in ADR-009)
- Policy-based Authorization (Rollen-Gates für Schlüsseloperationen)
- Resource-based Authorization (Tenant-Subtree-Scoping via `IAuthorizationHandler`)
- Rate-Limiting auch für Admin-APIs (gleiche Machinerie)

### Cache- und Event-Infrastruktur

- Redis als Counter-Store, Plan-Cache, Hierarchie-Cache, Session-Store
- Tag-basierte Invalidation für Cascade-Szenarien (siehe ADR-003)
- Pub/Sub-Channel `metricgate:invalidations` für Sofort-Eviction
- TTL als Backstop auf jedem Cache-Eintrag

### Betrieb (Operations)

- Health-Checks pro Service (DB, Redis, Kafka)
- Strukturierte Logs mit Serilog + Correlation ID über Service-Grenzen
- OpenTelemetry-Traces über die gesamte Pipeline
- Docker Compose (alle drei Services + PostgreSQL × 3 + Redis + Redpanda + Keycloak + Jaeger)
- CI Pipeline (GitHub Actions)
- Integration Tests mit Testcontainers

---

## Architektur

### Topologie — 3 Microservices

| Service          | Rolle                                           |
|------------------|-------------------------------------------------|
| **Plans**        | Tenants, Hierarchie, Pläne, API-Keys, Lifecycle |
| **Enforcement**  | Hot-Path-Check, Counter, Rate-Limits            |
| **Usage**        | Event-Persistierung, Aggregation, Reports       |

**Warum drei Services:**

- Drei deutlich unterschiedliche Lastprofile (siehe ADR-006): Plans ist write-rare und konfigurations-lastig, Enforcement ist latenzkritisch und horizontal skalierbar, Usage ist write-heavy auf Ingest-Seite und query-heavy auf Reports-Seite
- Eigene Datenbank pro Service — keine Shared-Database-Antipatterns
- Asynchrone Kommunikation via Kafka, wo Eventual Consistency akzeptabel ist
- Synchrone HTTP-Kommunikation nur auf dem Cache-Miss-Pfad (Enforcement → Plans)

> Stärker als ein Modular Monolith, aber bewusst auf drei Services begrenzt. Kein verteiltes Service-Mesh, kein Service-Discovery-Overhead.

### Architekturstil pro Service: Clean Architecture

Jeder Service folgt intern Clean Architecture mit horizontalen Schichten (Domain, Application, Infrastructure, API). Diese Wahl ist sachlich begründet: Plans hat eine echte Domäne mit Hierarchie-Invarianten und Plan-Vererbungs-Constraints, Enforcement hat Token-Bucket-Semantik und Counter-Rollback-Regeln, Usage hat Aggregations-Logik. Diese Domänen rechtfertigen schichtbasierte Architektur über einen Slice-basierten Ansatz hinaus.

Konsistenter Stil über alle drei Services hinweg, weil keine der Services so klein oder Feature-orientiert ist, dass Vertical Slices objektiv besser passen würden.

### Module pro Service

#### Plans Service

1. **Tenant Hierarchy** — Tenant-CRUD, Move-Operationen, Hierarchie-Validierung
2. **Plans & Assignments** — Plan-Definitionen, Plan-Zuweisungen, Aggregat-Validierung
3. **API Keys** — Key-Generierung, Rotation, Revoke, Scope-Verwaltung
4. **Event Publishing** — Domain-Events nach Kafka (`plans.changes`)

#### Enforcement Service

1. **Plan Resolution** — API-Key → Tenant → Effektiver Plan, mit Cache
2. **Counter Logic** — Fixed-Window-Counter (Quota), Token-Bucket (Rate-Limit)
3. **Authorization** — API-Key-Scope-Check, Tenant-Match
4. **Cache Invalidation** — Pub/Sub-Subscriber, Tag-basierte Eviction
5. **Event Publishing** — Usage-Events nach Kafka (`usage.events`)

#### Usage Service

1. **Event Ingestion** — Kafka-Consumer, idempotente Persistierung
2. **Aggregation** — Background-Worker für Periode-Summen
3. **Reports API** — Subtree-scoped Queries für Tenant-Admins
4. **Hierarchy Read Model** — denormalisierte Tenant-Hierarchie aus `plans.changes`

#### Querschnitt (alle Services)

- **Mediator-Pattern** mit eigener minimaler Abstraktion (~30 LOC, kein MediatR)
- **Authorization Pipeline** mit Policy- und Resource-based Handlers
- **Observability** mit Serilog + OpenTelemetry
- **Health Checks** für DB, Cache, Message-Bus

---

## Enforcement-Pipeline

Die Enforcement-Pipeline ist der kritische Hot-Path. Jeder Schritt ist explizit, jeder Schritt darf ablehnen.

### Pipeline-Schritte

```
Request mit API-Key
        │
        ▼
┌──────────────────────┐
│ 1. API-Key-Lookup    │ ─── Cache-Hit? ──┐
│                      │                  │
└──────────┬───────────┘                  │
           │ Cache-Miss                   │
           ▼                              │
┌──────────────────────┐                  │
│ 2. Plans-Service-    │                  │
│    HTTP-Call         │                  │
│    + Cache-Schreiben │                  │
└──────────┬───────────┘                  │
           │                              │
           └────────► Tenant + Plan ◄─────┘
                            │
                            ▼
                  ┌──────────────────────┐
                  │ 3. Rate-Limit-Check  │
                  │    Token-Bucket Lua  │
                  └──────────┬───────────┘
                             │ Allow
                             ▼
                  ┌──────────────────────┐
                  │ 4. Quota-Check       │
                  │    Fixed-Window INCR │
                  └──────────┬───────────┘
                             │ Allow
                             ▼
                  ┌──────────────────────┐
                  │ 5. Usage-Event       │
                  │    Kafka publish     │
                  └──────────┬───────────┘
                             │
                             ▼
                       Allow + Metadata
```

### Deny-Pfade

| Schritt | Deny-Grund | Counter-Rollback |
|---------|------------|------------------|
| 1 | API-Key unbekannt oder revoked | nein |
| 2 | Plans-Service nicht erreichbar (degraded) | nein |
| 3 | Rate-Limit erreicht | nein (Token bereits konsumiert, refillt sich) |
| 4 | Quota erreicht | ja (DECR auf Counter) |
| 5 | Kafka-Publish-Fehler | nein (Allow wird trotzdem zurückgegeben, Event wird gepuffert) |

> **Wichtig:** Schritt 5 ist nicht authoritativ für die Allow-Entscheidung. Wenn Kafka unerreichbar ist, wird das Usage-Event in einem lokalen Outbox-Buffer gehalten und später nachgesendet. Das System bleibt verfügbar, der Usage-Bericht hat im Worst Case wenige Minuten Lag.

---

## Microservices-Kommunikation

### Synchrone HTTP-Kommunikation

Genau ein Pfad ist synchron: Enforcement → Plans bei Cache-Miss.

| Aspekt | Details |
|---|---|
| Auth | Internal JWT (siehe ADR-009) |
| Timeout | 200ms hart, mit Circuit Breaker |
| Fallback | Bei Plans-Ausfall: stale Cache erweitern, „degraded mode" loggen |
| Retry | Einmal mit kurzem Backoff (50ms) |

### Asynchrone Kafka-Kommunikation

Alle anderen Service-zu-Service-Daten fließen über Kafka.

| Topic | Producer | Consumer | Zweck |
|---|---|---|---|
| `plans.changes` | Plans | Enforcement, Usage | Cache-Invalidation, Read-Model-Sync |
| `usage.events` | Enforcement | Usage | Verbrauchs-Persistierung |
| `audit.events` | Plans, Usage | (zukünftig) | Audit-Trail-Aggregation |

**Konventionen:**

- JSON-Payload, kein Schema Registry in V1
- Versionierung per Konvention (`event_version` Feld)
- Partition Key = `tenantId` für Ordering pro Tenant
- At-Least-Once-Delivery — Idempotenz im Consumer

> **V2-Perspektive:** Schema Registry mit Avro für Production-Härtung. Nicht in V1.

---

## Datenmodell

Drei Services, drei Datenbanken. Hier die wichtigsten Entitäten pro Service.

### Plans Service

#### `Tenant`

| Feld | Typ | Beschreibung |
|---|---|---|
| `Id` | UUID | Primärschlüssel |
| `ParentId` | UUID? | FK → Tenant (nullable für Root) |
| `Type` | enum | `Root`, `Reseller`, `SubReseller`, `Customer` |
| `Name` | string | Anzeigename |
| `CreatedAt` | timestamp | Erstellungszeit |

Constraint: `(Type = Root AND ParentId IS NULL) OR (Type <> Root AND ParentId IS NOT NULL)` (siehe ADR-001).

#### `Plan`

| Feld | Typ | Beschreibung |
|---|---|---|
| `Id` | UUID | Primärschlüssel |
| `OwnerTenantId` | UUID | FK → Tenant (Plan-Definitions-Eigner) |
| `Name` | string | z.B. "Pro Plan 10k" |
| `MonthlyQuota` | long | Monatliches Limit |
| `RateLimitCapacity` | int | Token-Bucket-Kapazität |
| `RefillRatePerSecond` | float | Token-Refill |

#### `TenantPlanAssignment`

| Feld | Typ | Beschreibung |
|---|---|---|
| `Id` | UUID | Primärschlüssel |
| `TenantId` | UUID | FK → Tenant |
| `PlanId` | UUID | FK → Plan |
| `ValidFrom` | timestamp | Aktiv ab |
| `ValidUntil` | timestamp? | Aktiv bis (nullable für unbegrenzt) |

#### `ApiKey`

| Feld | Typ | Beschreibung |
|---|---|---|
| `Id` | UUID | Primärschlüssel |
| `TenantId` | UUID | FK → Tenant |
| `KeyHash` | string | SHA-256 des Keys (Klartext nie persistiert) |
| `Scopes` | string[] | z.B. `["check", "read-usage"]` |
| `CreatedAt` | timestamp | Erstellungszeit |
| `ExpiresAt` | timestamp? | Optional |
| `RevokedAt` | timestamp? | Falls revoked |
| `SupersededBy` | UUID? | FK → ApiKey (bei Rotation, Grace-Period) |

#### `OutboxEntry`

Standard Outbox-Pattern für Kafka-Publishing nach Tenant- oder Plan-Änderungen. Struktur analog zu Ingestor.

### Enforcement Service

Kein PostgreSQL-Schreibmodell auf dem Hot-Path. Alle State-Daten in Redis. Eigene PostgreSQL-DB für:

- Konfigurations-Snapshots (welche Tenants, welche Pläne — als denormalisiertes Read-Model aus `plans.changes`, ähnlich Materialized View)
- Audit-Log lokaler Enforcement-Entscheidungen (optional, für Debugging)

### Usage Service

#### `UsageEvent`

| Feld | Typ | Beschreibung |
|---|---|---|
| `Id` | UUID | Primärschlüssel |
| `EventId` | string | Eindeutige Event-ID aus Kafka (Idempotenz) |
| `TenantId` | UUID | FK → Tenant (denormalisiert) |
| `ApiKeyId` | UUID | FK → ApiKey (denormalisiert) |
| `Timestamp` | timestamp | Zeitpunkt der Anfrage |
| `Endpoint` | string | Aufgerufener Endpoint |
| `Allowed` | bool | Erlaubt oder abgelehnt |
| `ResponseTimeMs` | int? | Latenz (falls vom Konsumenten gemeldet) |

Partitionierung nach Monat für Pruning und Query-Effizienz.

#### `UsageAggregate`

| Feld | Typ | Beschreibung |
|---|---|---|
| `Id` | UUID | Primärschlüssel |
| `TenantId` | UUID | FK → Tenant |
| `Period` | string | z.B. `monthly:2026-05` |
| `TotalCalls` | long | Summe aller Calls |
| `AllowedCalls` | long | Summe Allow |
| `DeniedCalls` | long | Summe Deny |
| `ComputedAt` | timestamp | Aggregations-Zeitpunkt |

#### `TenantHierarchyReadModel`

Denormalisierte Hierarchie aus `plans.changes` für effiziente Subtree-Queries in Reports. Nicht authoritativ — die Wahrheit liegt in Plans.

---

## Technischer Stack

### Core

- .NET 10
- ASP.NET Core Minimal API
- Worker Service (BackgroundService)
- PostgreSQL 17
- EF Core 10

### Runtime / Infra

- Docker Compose (3 Services + 3 PostgreSQL + Redis + Redpanda + Keycloak + Jaeger)
- GitHub Actions (Build, Test, Lint pro Service)
- OpenTelemetry (Traces + Metriken über Service-Grenzen)
- Serilog mit strukturierter JSON-Ausgabe und Correlation IDs

### Caching und Messaging

- Redis 8.2 (Counter, Plan-Cache, Hierarchie-Cache, Session-Store, Pub/Sub)
- Redpanda (Kafka-API-kompatibel, leichter als Kafka für Solo-Setup)

### Auth

- Keycloak (OIDC-Provider)
- Internal JWT für Service-zu-Service (Issuer pro Service)

### Tests

- xUnit
- Shouldly
- NSubstitute
- Testcontainers (PostgreSQL, Redis, Redpanda)
- BenchmarkDotNet (Hot-Path-Latenz Cache-Hit/Miss)
- NetArchTest (Service-Boundary-Regeln und Clean-Architecture-Schichten)

### API-Dokumentation

- Scalar (OpenAPI 3.1) pro Service
- ProblemDetails (RFC 9457) für alle Fehlerfälle

---

## Explizite Nicht-Ziele

- **Kein Frontend in V1** — reine APIs, OpenAPI/Scalar als Oberfläche. Angular-Admin-UI ist V2 und wird separat geplant.
- **Kein Kubernetes** — Docker Compose reicht für Solo-Setup
- **Kein Cloud-Deployment** — lokal lauffähig, kein Azure/AWS-Provisioning
- **Kein API-Gateway / Reverse Proxy** — Enforcement ist ein Check-Service, kein Layer-7-Proxy
- **Keine echte Billing-Integration** — Overage-Events werden persistiert, kein Stripe/Paddle-Connector
- **Keine Multi-Region-Replikation** — Single-Redis, Single-Kafka pro Deployment
- **Kein Schema Registry** — JSON-Events, Versionierung per Konvention
- **Keine Webhook-Notifications** — Reports werden gepullt
- **Kein vollständiger Observability-Stack** — OpenTelemetry zu Jaeger reicht (Prometheus/Grafana wurde in Ingestor demonstriert)
- **Keine Sliding-Window-Quotas** — nur Fixed-Window in V1 (siehe ADR-004)
- **Keine Service-Mesh-Kommunikation** — direkter HTTP- und Kafka-Verkehr

---

## Build-Reihenfolge

12 Wochen geplant. Realistische Schätzung für Solo-Entwicklung mit production-grade Anspruch.

### Phase 1: Plans Service Grundgerüst (Wochen 1–3)

- Solution-Struktur, Docker Compose mit PostgreSQL für Plans
- Clean-Architecture-Schichten etabliert (Domain, Application, Infrastructure, API)
- Eigene Mediator-Abstraktion implementiert
- DB-Schema: `Tenant`, `Plan`, `TenantPlanAssignment`, `ApiKey`, `OutboxEntry`
- Tenant-CRUD mit Hierarchie-Validierung (Adjacency List, Depth-Check)
- Plan-Definition und Plan-Zuweisung mit Per-Tenant-Ceiling-Check
- API-Key-Erstellung mit Hash-Persistierung
- OIDC-Integration mit Keycloak (Realm-Setup im Compose)
- Erste ADRs: ADR-001 Hierarchy, ADR-002 Plan Inheritance, ADR-005 Mediator-Abstraktion

### Phase 2: Plans Service Lifecycle und Events (Wochen 4–5)

- API-Key-Rotation mit Grace-Period und `SupersededBy`-Verkettung
- API-Key-Revoke mit Outbox-Event
- Tenant-Move-Operation mit Constraint-Re-Validierung
- Aggregat-Overbooking-Erkennung mit Audit-Event
- Outbox-Polling und Kafka-Publishing nach Redpanda
- ADR-007 Kafka Topic Design
- Integration-Tests mit Testcontainers (PostgreSQL + Redpanda)

### Phase 3: Enforcement Service mit Caching (Wochen 6–7)

- Solution-Struktur für Enforcement, eigene PostgreSQL-DB, Redis im Compose
- Clean-Architecture-Schichten konsistent zu Plans
- Check-API mit API-Key-Header-Auth
- Plan-Resolution-Cache in Redis (Cache-Aside)
- Synchrone HTTP-Kommunikation Enforcement → Plans (Polly, Circuit Breaker)
- Pub/Sub-Subscriber für Cache-Invalidation
- Tag-basierte Eviction (`SADD`, `SMEMBERS`, `DEL`)
- ADR-003 Cache Invalidation
- Erste Hot-Path-Benchmarks mit BenchmarkDotNet

### Phase 4: Counter und Rate-Limit-Logik (Wochen 8–9)

- Fixed-Window-Counter mit `INCR` und TTL
- Token-Bucket Lua-Script für Rate-Limits
- Counter-Rollback bei Quota-Deny
- Reihenfolge Rate-Limit → Quota fest verdrahtet
- Usage-Event-Publishing nach Kafka mit lokalem Outbox-Buffer (Resilience)
- ADR-004 Counter Strategy
- BenchmarkDotNet für Cache-Hit/Cache-Miss-Latenz

### Phase 5: Usage Service (Wochen 10–11)

- Solution-Struktur für Usage, eigene PostgreSQL-DB
- Clean-Architecture-Schichten konsistent zu den anderen Services
- Kafka-Consumer für `usage.events` mit Idempotenz (Event-ID-Dedup)
- Persistierung in `UsageEvent` mit Monatspartitionierung
- Aggregations-Worker für `UsageAggregate`
- `plans.changes`-Consumer für Hierarchie-Read-Model
- Reports-API mit Subtree-Authorization (Resource-based)
- ADR-008 Idempotency for Usage Events

### Phase 6: Härtung, Observability, Dokumentation (Woche 12)

- OpenTelemetry-Trace-Propagation über alle Service-Grenzen (HTTP + Kafka)
- Health-Checks pro Service vollständig
- Failure-Tests: Plans nicht erreichbar, Redis weg, Kafka weg, Hierarchie-Cycle-Versuch
- Edge-Cases: API-Key-Rotation während aktiver Requests, Tenant-Move während Cache-Hit
- ADR-006 Service Communication, ADR-009 Service-to-Service Auth final
- README, ADRs, Runbook („Was tun bei verloreren Usage-Events?")
- CI/CD-Pipelines pro Service finalisieren

> **Realismus-Check:** Wenn Phase 4 oder 5 länger dauert als geplant, wird Phase 6 verkürzt. Was niemals geopfert werden darf: die ADRs und das README. Was geopfert werden kann (in V1.1 nachgeholt): Das vollständige Trace-Propagation-Setup, einzelne Edge-Case-Tests.

---

## Dokumentation (geplante ADRs)

| #   | Thema |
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

ADR-001 bis ADR-004 sind bereits geschrieben. ADR-005 bis ADR-009 entstehen während der Implementierung der entsprechenden Phasen.

---

## V2-Ausblick

Siehe `scope-v2.md` (wird separat erstellt):

- Angular + TypeScript Admin-Frontend für Tenant-Admins
- Cookie-Auth-Integration (war ursprüngliche Pflicht-Anforderung, wandert nach V2)
- Schema Registry mit Avro für Kafka-Events
- Sliding-Window-Quota-Option für ausgewählte Pläne
- Echte Cloud-Deployment-Pipeline (Azure Container Apps oder Fly.io)
- Mehrstufige Performance-Tests unter Last
