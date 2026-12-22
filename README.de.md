<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/wordmark/metricgate-wordmark-dark.svg">
  <img alt="MetricGate" src="docs/assets/wordmark/metricgate-wordmark-light.svg" width="390">
</picture>

**Plan-Limits für SaaS-APIs, in Echtzeit durchgesetzt, über ganze Tenant-Hierarchien.**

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

[English](README.md) · **Deutsch**

</div>

Du verkaufst deine API in Plänen: so viele Aufrufe pro Monat, so viele pro Sekunde.
MetricGate entscheidet bei jedem Aufruf, ob er noch im Plan des Aufrufers liegt, und antwortet, bevor deine API Arbeit investiert.
Jede Entscheidung zu einem aktiven Key, ob erlaubt oder abgelehnt, wird zu einem Nutzungsereignis für Abrechnung und Audit.
Reseller verwalten ihre eigenen Kunden und geben Pläne an sie weiter, und kein Kunde bekommt ein höheres Limit als sein Reseller.

Drei unabhängig deploybare .NET-Services teilen sich die Arbeit: Enforcement antwortet, Plans verwaltet Tenants, Pläne und Keys, und Usage hält fest, was verbraucht wurde.

---

## Ein Check, eine Antwort

Deine API schickt den Key des Aufrufers an MetricGate, bevor sie die Anfrage bearbeitet.
MetricGate antwortet mit `allow` oder `deny` und meldet bei `allow`, wie viel Budget noch übrig ist.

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

Ein `deny` nennt seinen Grund: `rate_limited`, `quota_exceeded`, `revoked_key` oder `unknown_key`.

**109 µs** p95 bei einem Cache-Treffer, das Ziel waren 10 ms.
[Benchmarks](docs/benchmarks.md)

---

## Was MetricGate kann

| Durchsetzen | Tenants organisieren | Nutzung erfassen |
|---|---|---|
| Erlauben oder ablehnen in Mikrosekunden, aus einem Redis-Cache | Root, Reseller, Kunde: Reseller verwalten ihre eigenen Kunden | Jede Entscheidung zu einem aktiven Key wird ein Nutzungsereignis auf Kafka |
| Monatskontingente als festes Zeitfenster, kurze Lastspitzen begrenzt durch einen Token Bucket | Pläne werden im Baum weitergegeben; das Limit eines Kunden liegt nie über dem seines Resellers | Doppelt zugestellte Ereignisse werden einmal gezählt |
| Ein gesperrter Key wirkt sofort nicht mehr; Rotation mit Übergangsfrist | Jede Admin-Aktion ist auf den eigenen Teilbaum des Aufrufers beschränkt | Pläne lassen sich mitten im Abrechnungszeitraum wechseln |

Jede Spalte hat ihren eigenen Service, und jeder Service hat seine eigene PostgreSQL-Datenbank.
Die Details stehen unter [Unter der Haube](#unter-der-haube).

### Die schwierigen Fälle

| Wenn ... | dann ... |
|---|---|
| ein Reseller einen Kunden in einen anderen Zweig verschiebt | löscht MetricGate Plan-Auflösungen, Hierarchie-Caches und Berechtigungsentscheidungen für den ganzen Teilbaum ([ADR-003](docs/adrs/003-cache-invalidation.md)) |
| ein Key bekannt wird und gesperrt wird | entfernt MetricGate ihn aus dem Cache; der nächste Check wird abgelehnt |
| Kafka ein Nutzungsereignis doppelt zustellt | zählt MetricGate es einmal, dedupliziert über die Event-ID ([ADR-008](docs/adrs/008-idempotency-usage-events.md)) |
| Kafka nicht erreichbar ist | antwortet MetricGate weiter und puffert Nutzungsereignisse in einer Outbox, bis Kafka wieder da ist |
| der Plans-Service ausfällt | antwortet MetricGate weiter aus dem gecachten Plan und verlängert dessen Lebensdauer ([Ausfallverhalten](docs/failure-modes.md)) |

---

## Wie alles zusammenspielt

```mermaid
flowchart LR
    Consumer["Deine SaaS-API"] -->|"Check mit API-Key"| Enf["Enforcement<br/>erlauben oder ablehnen"]
    Enf <-->|"Zähler, Plan-Cache"| Redis[("Redis")]
    Enf -.->|"Cache-Miss"| Plans["Plans<br/>Tenants, Pläne, Keys"]
    Enf -->|"usage.events"| Kafka{{"Redpanda<br/>Kafka API"}}
    Plans -->|"plans.changes"| Kafka
    Kafka -->|"usage.events, plans.changes"| Usage["Usage<br/>Ereignisse, Berichte"]
    Kafka -.->|"plans.changes"| Enf
    Admin["Admin-Oberfläche<br/>Rails, im Aufbau"] --> Plans
    Admin --> Usage
    Admin -.->|"Login"| Keycloak["Keycloak<br/>OIDC"]

    classDef svc fill:#0d6457,stroke:#71e2ca,color:#f5f5f5
    classDef infra fill:#0e3c36,stroke:#397d6e,color:#f5f5f5
    classDef ext fill:#141718,stroke:#71e2ca,color:#71e2ca
    class Enf,Plans,Usage svc
    class Redis,Kafka,Keycloak infra
    class Consumer,Admin ext
```

1. Deine API fragt bei jedem Aufruf Enforcement.
   Enforcement antwortet aus Redis und fragt Plans nur dann per HTTP, wenn ein Key noch nicht im Cache liegt.
2. Jede Entscheidung zu einem aktiven Key geht als Nutzungsereignis an Kafka, und Usage speichert und aggregiert es.
3. Wenn sich ein Plan, ein Key oder ein Tenant ändert, veröffentlicht Plans die Änderung.
   Enforcement verwirft die betroffenen Cache-Einträge, und Usage aktualisiert seine Lookups.
4. Die Admin-Oberfläche spricht mit Plans und Usage, nie direkt mit den Datenbanken.

Lokal startet Docker Compose alles: drei Services, drei PostgreSQL-Datenbanken, ein Redis, einen Redpanda-Cluster und ein Keycloak-Realm.

---

## Stand

Das Backend ist fertig: Enforcement, Plans, Usage, Härtung und Benchmarks.
[v2.0.0](https://github.com/goldbarth/MetricGate/releases/tag/v2.0.0) hat einen Angular-Admin-Client hinter einem ASP.NET-Core-BFF ergänzt.

**In Arbeit:** Eine Admin-Oberfläche mit Ruby on Rails und Hotwire im verspielten Pixel-Art-Stil ersetzt den Angular-Client und das BFF ([ADR-014](docs/adrs/014-rails-frontend.md)).
Geschäftslogik und Daten bleiben in den .NET-Services.
Login über OIDC, serverseitige Sessions und die Berechtigungs-Policies funktionieren; das Design-System entsteht gerade.
[Umsetzungsplan](docs/plan-rails-frontend-de.md) ([English](docs/plan-rails-frontend-en.md))

<details>
<summary>Rails-Meilensteine</summary>

| Meilenstein | Umfang | Stand |
|---|---|---|
| [M12](https://github.com/goldbarth/MetricGate/milestone/12) | Entscheidung und Verträge: ADR-014, OpenAPI-Spezifikationen, Drift-Check | ☑ Fertig |
| [M13](https://github.com/goldbarth/MetricGate/milestone/13) | Backend-Vorbereitung: Issuer `web`, Keys pro Issuer, Keycloak-Client | ☑ Fertig |
| [M14](https://github.com/goldbarth/MetricGate/milestone/14) | Walking Skeleton: Rails-App, Compose, OIDC-Session, Service-Clients, CI | ☑ Fertig |
| [M15](https://github.com/goldbarth/MetricGate/milestone/15) | Autorisierung: Containment-Regel, Pundit-Policies, Abgleich mit den BFF-Tests | ◐ In Arbeit |
| [M16](https://github.com/goldbarth/MetricGate/milestone/16) | Pixel-Art-Design-System: Tokens, Themes, Schriften, Sprites, Komponenten | ◐ In Arbeit |
| [M17](https://github.com/goldbarth/MetricGate/milestone/17) | Funktionsgleichheit: acht Features und ein Compose-Integrationsjob | ☐ Offen |
| [M18](https://github.com/goldbarth/MetricGate/milestone/18) | Umstellung: Angular und das BFF entfernen | ☐ Offen |
| [M19](https://github.com/goldbarth/MetricGate/milestone/19) | Nutzungsstatistik: Nutzungsbericht und SVG-Diagramme | ☐ Offen |

</details>

Das V2-Frontend bleibt bis zur Umstellung im Repository: [V2-Admin-Frontend und BFF](docs/v2-bff-angular.md) (englisch).

---

## Ausprobieren

**Voraussetzungen:** [.NET 10 SDK](https://dotnet.microsoft.com/de-de/download/dotnet/10.0) und [Docker](https://docs.docker.com/get-docker/)

```bash
cp .env.example .env          # required before the first up
docker compose up -d          # builds and starts the full stack (infra + all 3 services)
```

`docker compose up -d` baut jedes Service-Image aus seinem Dockerfile und startet den ganzen Stack.
Die Host-Ports sind die `.env`-Standardwerte aus der Tabelle unten.
Um stattdessen einen einzelnen Service aus dem Quellcode gegen die Compose-Infrastruktur zu starten, nutze zum Beispiel `dotnet run --project src/Plans/Plans.Api` (lauscht auf `:5000`).

In **Development** wendet `Plans.Api` beim Start die EF-Migrationen an und legt eine kleine, zum Realm passende Tenant-Hierarchie an (`Root → Acme → Beta`, mit den festen `tenant_id`s, die die Seed-Benutzer `reseller-acme` und `customer-beta` tragen).
Ein frischer Stack ist so ohne manuelles `dotnet ef database update` oder SQL-Seed vorführbar.
In Produktion laufen Migrationen als eigener, geprüfter Deploy-Schritt, und es wird nie geseedet.

| Oberfläche | URL |
|---|---|
| Plans-API-Doku (Scalar) | http://localhost:5000/scalar |
| Enforcement-API-Doku (Scalar) | http://localhost:5001/scalar |
| Usage-API-Doku (Scalar) | http://localhost:5002/scalar |
| Keycloak-Admin | http://localhost:8080 |
| Jaeger UI | http://localhost:16686 |

Ein vorbereitetes Demo-Realm enthält einen Root-Admin, einen Reseller und zwei Kunden-Tenants für manuelle End-to-End-Tests.

### Demo-API-Key (Check-Pfad)

In **Development** legt der Plans-Seed außerdem einen Demo-Plan für den Kunden-Tenant `Beta` an, dazu einen **Demo-API-Key**, damit der Check-Pfad von Enforcement sofort funktioniert.
Der Key liegt in der Plans-Datenbank und nicht im Keycloak-Realm, weil API-Keys ein Konzept der Plans-Domäne sind.
Gespeichert wird nur der SHA-256-Hash des Keys, wie bei jedem echten Key.
Schick ihn im Header `X-Api-Key`:

```bash
curl -X POST http://localhost:5001/check -H "X-Api-Key: demo-metricgate-key"
# → {"decision":"allow", ... ,"plan":{"name":"Demo Plan", ...},
#    "counters":{"rateLimitTokensRemaining":9.0,"quotaRemaining":999}}
```

Bei `allow` enthält die Antwort zusätzlich ein `counters`-Objekt mit dem Restbudget des Tenants **nach** dieser Anfrage.
`rateLimitTokensRemaining` ist die Zahl der verbleibenden Tokens im Token Bucket, mit Nachkommastellen, weil das Auffüllen zeitbasiert ist.
`quotaRemaining` ist die Zahl der verbleibenden Anfragen im monatlichen Kontingent.
`deny`-Antworten enthalten kein `counters`.
Das Feld ist zusätzlich und nullable, V1-Clients, die es ignorieren, sind also nicht betroffen.

> **Nur für Development.** `demo-metricgate-key` ist ein bekannter, geseedeter Zugang und wird außerhalb von Development nie angelegt.
> Produktion seedet ihn weder noch liefert sie ihn aus.

### Rails-Frontend starten

Das Rails-Frontend läuft über HTTPS mit `Secure`-Session-Cookies, und Browser und Container müssen denselben Keycloak-Issuer sehen.
Dafür ist eine einmalige lokale Einrichtung nötig.

Exportiere ein Dev-Zertifikat in den Pfad, den Compose einbindet, vertraue ihm und mach es für den Nicht-Root-Benutzer des Containers lesbar:

```bash
dotnet dev-certs https -ep ~/.aspnet/https/aspnetapp.pfx -p devcert
dotnet dev-certs https --trust
chmod 644 ~/.aspnet/https/aspnetapp.pfx
```

Setz `BFF_HTTPS_CERT_PASSWORD=devcert` in der `.env`; der Rails-Container liest das Zertifikatspasswort daraus.
Trag `127.0.0.1 keycloak` in deine Hosts-Datei ein (`/etc/hosts` oder `C:\Windows\System32\drivers\etc\hosts`), damit Browser und Container Keycloak unter demselben Namen (`keycloak:8080`) auflösen und das `iss` im Token passt.

Ergänze diese Zeilen in der `.env` für das Rails-Profil.
Die Werte sind die Development-Standardwerte aus dem [Dev-Realm-Seed](infra/keycloak/realm-export.json) (Client-Secret von `metricgate-web`) und den [Plans-Development-Einstellungen](src/Plans/Plans.Api/appsettings.Development.json) (Issuer-Key `web`); nutze sie nicht außerhalb der lokalen Entwicklung.

```dotenv
WEB_RAILS_PORT=7004
WEB_RAILS_OIDC_CLIENT_SECRET=metricgate-web-secret
WEB_RAILS_INTERNAL_JWT_SECRET=dev-internal-web-key-change-in-production
```

`WEB_RAILS_SECRET_KEY_BASE` muss ein zufälliger Wert sein.
Häng ihn so an:

```bash
echo "WEB_RAILS_SECRET_KEY_BASE=$(openssl rand -hex 64)" >> .env
```

Compose liest diese Werte beim Anlegen eines Containers; nach einer Änderung erzeugst du den Service neu mit `docker compose --profile rails up -d --force-recreate web-rails`.

```bash
docker compose --profile rails up -d --build
curl -kfsS https://localhost:7004/up
```

**Login prüfen:** Öffne `https://localhost:7004`, wähle **Sign in with Keycloak** und melde dich als `reseller-acme` an (Passwort `reseller_secret`).
Die Startseite zeigt die Benutzer-ID, die Rolle `reseller-admin` und die Tenant-ID.
Erscheint die Fehlerseite beim Anmelden, schau in `docker compose logs web-rails`: `unauthorized_client` bedeutet ein falsches `WEB_RAILS_OIDC_CLIENT_SECRET`.

**Logout prüfen:** Wähle **Log out** auf der Startseite.
Keycloak beendet seine Session und schickt dich zurück zu `https://localhost:7004/`, das auf die Anmeldeseite weiterleitet; bei der nächsten Anmeldung fragt Keycloak wieder nach dem Passwort.

Mehr zur Rails-App, ihren Einstellungen und ihren Checks: [Rails-README](src/Web/Rails/README.md) (englisch).

---

## Unter der Haube

### Services

| Service | Verantwortung | Profil |
|---|---|---|
| **Plans** | Tenant-Hierarchie, Pläne, Planzuweisungen, API-Keys, Lifecycle-Operationen | Wenig Traffic, selten Schreibzugriffe, konfigurationslastig |
| **Enforcement** | Check-API im Hot Path, Zähler- und Rate-Limit-Zustand in Redis | Latenzkritisch, leselastig, horizontal skalierbar |
| **Usage** | Speichern von Ereignissen, Aggregation, Reports-API | Schreiblastig beim Ingest, abfragelastig bei Berichten, append-only |

Jeder Service hat seine eigene Datenbank.
Synchron kommuniziert wird nur auf dem Cache-Miss-Pfad (Enforcement → Plans); alles andere läuft asynchron über Kafka.
Intern folgt jeder Service der Clean Architecture (Domain, Application, Infrastructure, API).
Die Domänenlogik in jedem Service (Hierarchie-Invarianten, Zählersemantik, Aggregationsregeln) rechtfertigt Schichten statt eines Slice-basierten Ansatzes.

### Authentifizierung

| Aufrufer | Mechanismus | Schnittstelle |
|---|---|---|
| Externer API-Client | API-Key im Header | Enforcement-Check-API |
| Tenant-Admin | OIDC (Keycloak), Tokens serverseitig im Frontend gehalten | Plans-Admin-API, Usage-Reports-API |
| Service zu Service | Internes JWT ([ADR-009](docs/adrs/009-service-to-service-auth.md)) | Enforcement → Plans beim Cache-Miss, Frontend → Plans und Usage |

**Policy-basiert:** Rollenprüfungen (Key-Rotation, Reseller anlegen, Plan zuweisen).
**Ressourcen-basiert:** Ein eigener `IAuthorizationHandler` ermittelt zur Laufzeit den Teilbaum des Aufrufers und prüft, ob die Ressource dazugehört.
**Rate Limiting pro Tenant:** Dieselbe Mechanik, die die Limits für Kunden durchsetzt, schützt auch die Admin-APIs.

### Caching-Strategie

| Cache | Zweck | Invalidierung |
|---|---|---|
| Plan-Auflösung (Enforcement) | API-Key → Tenant + effektiver Plan + Limits | TTL + Pub/Sub auf `plans.changes` |
| Kontingentzähler | `INCR` im festen Zeitfenster pro Tenant und Periode | TTL passend zum Ende des Zeitfensters |
| Rate-Limit-Buckets | Token-Bucket-Zustand pro Tenant | Atomare Änderung per Lua-Skript |
| Tenant-Hierarchie | Aufgelöste Elternketten | Tag-basierte Kaskade bei `TenantHierarchyChanged` |
| Session-Store | Admin-Authentifizierung | Übliche Session-TTL |

Der nicht triviale Fall ist die Hierarchie-Kaskade: Ein einziges `TenantHierarchyChanged`-Ereignis invalidiert Plan-Auflösungen, Hierarchie-Caches und Berechtigungsentscheidungen für einen ganzen Teilbaum.
Das Design der tag-basierten Verdrängung steht in [ADR-003](docs/adrs/003-cache-invalidation.md).

### Latenz im Hot Path

BenchmarkDotNet misst p50, p95 und p100 für Cache-Treffer, Cache-Miss und Dauerdurchsatz.
Das gemessene p95 bei einem Cache-Treffer liegt bei **109 µs**, 91-mal unter dem Ziel von 10 ms.
Bei 50 gleichzeitigen Aufrufern liegt die Latenz pro Anfrage bei **4 µs**.
[Details](docs/benchmarks.md)

### Tech-Stack

| Bereich | Technologie |
|---|---|
| Runtime | .NET 10 |
| API | ASP.NET Core Minimal API |
| ORM | EF Core 10, Npgsql |
| Hintergrundjobs | .NET Worker Host (`BackgroundService`) |
| Message Broker | Redpanda (Kafka API) |
| Cache / Zähler / Sessions | Redis 8 |
| Auth-Provider | Keycloak (OIDC) |
| Request-Dispatch | Kein Mediator; Application-Services werden direkt injiziert ([ADR-005](docs/adrs/005-mediator-abstraction.md)) |
| Admin-Frontend | Ruby on Rails, Hotwire (im Aufbau, ersetzt Angular und das BFF) |
| Logging | `Microsoft.Extensions.Logging` (strukturiert) |
| Tracing | OpenTelemetry → Jaeger |
| Tests | xUnit, Shouldly, NSubstitute, Testcontainers, BenchmarkDotNet |
| API-Doku | `Microsoft.AspNetCore.OpenApi` + Scalar UI (`/scalar`) |
| Container | Docker, Docker Compose |

### Architekturentscheidungen

Jede Entscheidung, die nicht offensichtlich war, ist als ADR festgehalten (englisch).

| ADR | Entscheidung | Kurz gesagt |
|---|---|---|
| [001](docs/adrs/001-tenant-hierarchy.md) | Tenant-Hierarchie | Adjacency List, höchstens drei Ebenen |
| [002](docs/adrs/002-plan-inheritance.md) | Plan-Vererbung | Die Limits eines Kindes bleiben in denen der Eltern; gezählt wird nur beim verbrauchenden Tenant |
| [003](docs/adrs/003-cache-invalidation.md) | Cache-Invalidierung | TTL, Pub/Sub-Verdrängung und tag-basierte Kaskaden, jeweils wo sie passen |
| [004](docs/adrs/004-counter-strategy.md) | Zählerstrategie | Festes Zeitfenster für Kontingente, Token Bucket für Rate Limits, beides bei jedem Aufruf geprüft |
| [005](docs/adrs/005-mediator-abstraction.md) | Kein Mediator | Application-Services direkt injiziert, kein MediatR |
| [006](docs/adrs/006-service-communication.md) | Service-Kommunikation | HTTP nur beim Cache-Miss, Kafka für jede Zustandsweitergabe |
| [007](docs/adrs/007-kafka-topic-design.md) | Kafka-Topics | Topic-Design und Partitionierung für `plans.changes` und `usage.events` |
| [008](docs/adrs/008-idempotency-usage-events.md) | Idempotente Nutzungsereignisse | Event-ID vom Producer, beim Ingest dedupliziert |
| [009](docs/adrs/009-service-to-service-auth.md) | Service-zu-Service-Auth | Internes JWT statt mTLS |
| [010](docs/adrs/010-frontend-auth-bff.md) | Frontend-Auth (V2) | Das BFF hält die Tokens; der Browser bekommt nur ein Session-Cookie |
| [011](docs/adrs/011-frontend-state-data-fetching.md) | Frontend-State (V2) | Signals und `httpResource`; RxJS nur für zeitbasierten Zustand |
| [012](docs/adrs/012-bff-user-authorization.md) | Benutzer-Autorisierung (V2) | Durchgesetzt im BFF; Plans kennt nur die Service-Identität |
| [013](docs/adrs/013-subtree-containment.md) | Teilbaum-Containment | Eine gemeinsame Containment-Regel, pro Pfad getrennt angewendet |
| [014](docs/adrs/014-rails-frontend.md) | Rails-Frontend | Rails und Hotwire ersetzen Angular und das BFF |

### Bewusst nicht enthalten

- Verhalten als API-Gateway oder Reverse Proxy: Enforcement ist ein *Check-Service*, kein Proxy.
- Echte Abrechnungsanbindung: Überschreitungsereignisse werden erzeugt und gespeichert; ein Zahlungsanbieter ist nicht angebunden.
- Multi-Region-Replikation für Redis oder Kafka.
- Schema Registry für Kafka-Ereignisse: JSON, versioniert per Konvention.
- Webhook-Benachrichtigungen: Berichte werden abgerufen.
- Vollständiger Observability-Stack: nur OpenTelemetry nach Jaeger (Prometheus und Grafana zeigt bereits [Ingestor](https://github.com/goldbarth/Ingestor)).

---

## Entwicklung

### Tests

| Projekt | Umfang | Ansatz |
|---|---|---|
| `Tests.{Plans,Enforcement,Usage}.Unit` | Zählerlogik, Token Bucket, Hierarchie-Auflösung, Authorization-Handler | Reine Unit-Tests, kein I/O |
| `Tests.{Plans,Enforcement,Usage}.Integration` | Kompletter Enforcement-Pfad mit Cache-Treffer und -Miss, Weitergabe von Planänderungen, kaskadierende Hierarchie-Invalidierung | Testcontainers (PostgreSQL, Redis, Redpanda) |
| `Tests.Architecture` | Service-Grenzen, keine Code-Abhängigkeiten zwischen Services, Schichtregeln der Clean Architecture | NetArchTest |
| `Benchmarks.Enforcement` | Latenz im Hot Path (Cache-Treffer / Cache-Miss) und Dauerdurchsatz (1/10/50 gleichzeitig) | BenchmarkDotNet, siehe [docs/benchmarks.md](docs/benchmarks.md) |

```bash
dotnet test MetricGate.slnx -c Release
```

Die Rails-App hat eigene Checks: [Rails-README](src/Web/Rails/README.md#checks).

### CI/CD

GitHub Actions führt [`ci.yml`](.github/workflows/ci.yml) bei jedem Push und Pull Request auf `main` aus.
Eine `concurrency`-Gruppe bricht überholte laufende Runs ab.
Der Workflow baut und testet nur; er veröffentlicht keine Images und deployt nichts.

Ein `changes`-Job erkennt, welche Teile des Repositorys sich geändert haben, und jeder Test-Job läuft nur, wenn seine Pfade betroffen sind.
Eine Änderung an `ci.yml` selbst startet alle Jobs.

| Job | Läuft, wenn | Was er prüft |
|---|---|---|
| Unit & Architecture Tests | Backend-Services, `tests/` oder gemeinsame Build-Dateien sich ändern | Unit-Suites von Plans, Enforcement und Usage sowie Architekturregeln |
| Integration Tests | wie oben | Integrations-Suites von Plans, Enforcement und Usage (Testcontainers) |
| BFF Build & Test | `src/Bff/`, seine Tests oder gemeinsame Build-Dateien sich ändern | Build und Testprojekte des BFF |
| OpenAPI Contract Drift | Quellen von Plans, Enforcement oder Usage, `contracts/openapi/` oder gemeinsame Build-Dateien sich ändern | Neu generierte OpenAPI-Specs stimmen mit den eingecheckten Verträgen überein |
| Harness & Maintainability Gates | `harness/`, C#-Quellen oder Build-Eingaben sich ändern | Harness-Selbsttests und die Maintainability-Gates |
| Rails Lint, Security, Tests & Docker Build | `src/Web/Rails/` oder die gespiegelten BFF-Autorisierungstests sich ändern | Rubocop, Brakeman, bundler-audit, Rails-Unit- und Systemtests, Docker-Image-Build |

```
Push / pull request to main
    └─► changes ─┬─► unit & architecture tests ┐
                 ├─► integration tests         │
                 ├─► BFF build & test          │ (each only when its paths changed)
                 ├─► OpenAPI contract drift    ├─► CI Gate
                 ├─► harness & maintainability │
                 └─► Rails checks              ┘
```

`ci-gate` (CI Gate) läuft immer und ist der einzige Pflicht-Statuscheck.
Er schlägt fehl, wenn ein gelaufener Job fehlgeschlagen ist oder abgebrochen wurde; übersprungene Jobs gelten als bestanden.

### Aufwand

Die Scope- und Issue-Dokumente enthalten keine Zeitschätzungen mehr.
KI-gestützte Entwicklung hat sie bedeutungslos gemacht: Eine geplante "Zwei-Wochen-Phase" war regelmäßig in einer einzigen konzentrierten Session erledigt.
Hier steht stattdessen der gemessene Aufwand.

| | Schätzung | Grundlage |
|---|---|---|
| Ohne KI: Mid-Level-Entwickler (~2 Jahre), ohne Hilfe | ~350-550 h | ~60 Issues im Tempo eines Mid-Level-Entwicklers allein, **plus** Einarbeitung in die Muster verteilter Systeme (Outbox, Idempotenz, Invalidierungskaskaden, Hierarchie per rekursivem CTE, Trace-Propagation), die man nach ~2 Jahren eher nachschlägt als aus dem Kopf kennt |
| Mit KI-Unterstützung (gemessen) | ~38 h konzentriert | Abstände der Commit-Zeitstempel über 10 Arbeitssessions |
| Beschleunigung | ~9-14× | reine Bauzeit **und** Zugang zu Wissen, siehe Anmerkung |

**Wie die gemessene Zahl entsteht:** ~38 konzentrierte Stunden sind die Summe der Spannen vom ersten bis zum letzten Commit pro Arbeitstag (Pausen eingeschlossen).
Das ist ein *Näherungswert* für aktive Zeit, keine erfassten Stunden.
Der Kalenderzeitraum waren ~4 Wochen (2026-05-05 → 06-02), in Teilzeit: Die Entwicklung lief neben Bewerbungen, Recherche zu Unternehmen und Kursarbeit, Kalenderwochen sagen also nichts über den Aufwand.

**Der Kompromiss.**
Die Beschleunigung betrifft die *reine Bauzeit, nicht die Lernzeit*.
Wer Low-Level-Implementierungen schnell generiert, wiederholt die technische Tiefe auf Verdrahtungsebene seltener von Hand, also genau den Muskel, den man durch eigenes Tippen aufbaut.
Der Ausgleich verschiebt sich nach oben: Mehr Zeit fließt in das Verstehen und Prüfen von Entwurfsmustern und High-Level-Architektur, in das kritische Lesen des generierten Codes, das Schreiben der ADRs und die Verantwortung für die Systementscheidungen statt für einzelne Tastenanschläge.
Ein Teil des Gewinns ist auch Zugang zu Wissen: Der Assistent hat idiomatische Muster genau dann geliefert, wenn sie gebraucht wurden, ehrlich gelesen ist ein Teil der Beschleunigung also verkürzte *Lernzeit* und nicht nur verkürztes Tippen.
KI verkürzt das *Tippen*, nicht das *Denken*; der Wert der Ingenieursarbeit hat sich von der Low-Level-Implementierung zu Architektur und Review verschoben.

Vollständige Auswertung, Messung pro Session und Begründung des Kompromisses: [Engineering Note: AI-Assisted Development](docs/ai-assisted-development.md) (englisch).

### Dokumentation

- [Scope V1 (English)](docs/scope-v1-en.md)
- [Scope V1 (Deutsch)](docs/scope-v1-de.md)
- [Scope V2 (English)](docs/scope-v2-en.md)
- [Scope V2 (Deutsch)](docs/scope-v2-de.md)
- [V2 Issues & Milestones](docs/metricgate-v2-issues.md)
- [V2-Admin-Frontend und BFF](docs/v2-bff-angular.md)
- [Rails-Frontend: Umsetzungsplan (English)](docs/plan-rails-frontend-en.md)
- [Rails-Frontend: Umsetzungsplan (Deutsch)](docs/plan-rails-frontend-de.md)
- [Architecture Decision Records](docs/adrs/)
- [Benchmark-Ergebnisse](docs/benchmarks.md)
- [Ausfallverhalten](docs/failure-modes.md)
- [Betriebshandbuch](docs/runbook.md)
- [Engineering Note: AI-Assisted Development](docs/ai-assisted-development.md)

---

## Lizenz

[MIT](LICENSE)
