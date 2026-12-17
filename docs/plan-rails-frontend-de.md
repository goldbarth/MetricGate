# MetricGate: Ruby-on-Rails-Frontend

[English version](plan-rails-frontend-en.md)

## Ziel

Angular und den ASP.NET-Core-BFF durch eine Rails-Anwendung mit Hotwire ablösen.
Die drei .NET-Services bleiben fachlich unverändert.
Das Ergebnis soll nicht nur funktional gleichwertig sein, sondern eine eigenständige, verspielte Pixel-Art-Oberfläche haben.

Warum migriert wird, wird in ADR-014 begründet (Phase 0), bevor Code entsteht.

## Architekturprinzip

Rails übernimmt Präsentation, Orchestrierung der API-Aufrufe, Session-Management **und die User-Autorisierung**.
Fachlogik und fachliche Datenhaltung bleiben vollständig in den .NET-Services.

Rails ist damit, wie heute der BFF, der einzige Ort, der prüft, ob ein User eine Aktion ausführen darf ([ADR-012](adrs/012-bff-user-authorization.md)).
Plans und Usage sehen auf `/internal/*` nur die Service-Identität.
Ein Fehler in der Rails-Autorisierung ist deshalb ein vollständiger Bypass der Subtree-Isolation.
Die Prüfung wird auf V1/BFF-Niveau gehärtet und getestet.

## Getroffene Entscheidungen

| # | Entscheidung | Folge |
|---|---|---|
| 1 | Rails ist Trust Anchor für User-Autorisierung | Rollen-Gate und Containment-Regel werden nach Ruby portiert, mit Testparität zu `Tests.Bff` |
| 2 | Usage bekommt `/internal/*`-Endpoints | Kleine Backend-Änderung in Usage; Usage-Statistiken sind neuer Scope nach der Parität |
| 3 | Eigener Issuer `web` mit eigenem Secret | Plans und Usage lösen den Signaturschlüssel pro Issuer auf; `bff` wird beim Cutover entfernt |
| 4 | Integrations-Job läuft gegen den echten Compose-Stack | Login über den echten Keycloak mit den Seed-Usern; `Tests.Bff.Integration` ist nur für den abgedeckten Ablauf Vorlage, nicht für die Technik (es läuft in-process mit Fakes) |
| 5 | Puma terminiert lokal TLS | Das Image behält Thruster als Default-Kommando; der Compose-Service startet Puma mit PEM-Zertifikat und -Schlüssel, die beim Containerstart aus dem gemounteten `.pfx` erzeugt werden (Thruster kann TLS nur über Let's Encrypt) |
| 6 | Rails läuft lokal unter `https://localhost:7004` | Exakte Redirect- und Post-Logout-URIs für `metricgate-web`; läuft parallel zum BFF auf 7003 |
| 7 | Session-Timeouts: 8 h absolut, 30 min idle | Per Umgebungsvariable konfigurierbar, diese Werte sind die Defaults |
| 8 | Sound-Effekte gehören zum Scope | Standardmäßig stumm, Mute-Schalter im Header |
| 9 | Theme, Scanlines und Sound über Schalter im Header, gespeichert in einem normalen Cookie | Der Server liest das Cookie und rendert direkt das richtige Theme, ohne Flackern; nicht im Session-Cookie |
| 10 | Fonts: Pixelify Sans und IBM Plex Mono | Pixelify Sans für Headlines, Labels und Buttons, IBM Plex Mono für Fließtext, Tabellen und Zahlen |
| 11 | "Rest ausgegraut" auf der Hierarchie-Karte meint die eigenen Knoten außerhalb des gewählten Knotens | Fremde Knoten werden nie geladen oder angezeigt (Lesepfad-Regel aus Phase 3) |
| 12 | Tracking über die Milestones M12 bis M19 (eine pro Phase) und das Label `rails` | Siehe Abschnitt [Umsetzung](#umsetzung) |

Entscheidungen 4 bis 12 wurden am 2026-12-17 beim Überführen des Plans in GitHub Issues getroffen.

## Stack

| Belang | Technologie |
|---|---|
| Framework | Aktuelle stabile Ruby- und Rails-Version, gepinnt |
| Frontend | Hotwire (Turbo, Stimulus), Importmap, Propshaft |
| Styling | `tailwindcss-rails` (Tailwind v4, `@theme`-Tokens) |
| Komponenten | ViewComponent, Lookbook für Vorschauen |
| Auth | `omniauth_openid_connect` (Authorization Code + PKCE), `omniauth-rails_csrf_protection` |
| Autorisierung | Pundit mit `verify_authorized` |
| Session-Store | Redis (bestehende Instanz, eigene DB-Nummer und Key-Prefix) |
| HTTP-Clients | Faraday mit expliziten Timeouts |
| Observability | OpenTelemetry Ruby → Jaeger, strukturierte Logs (Lograge) |
| Tests | Minitest, Capybara + Cuprite, WebMock, `json_schemer` |
| Qualität | `rubocop-rails-omakase`, `brakeman`, `bundler-audit` |

Rails bekommt keine eigene fachliche Datenbank.
Solid Queue, Solid Cache und Solid Cable werden nicht eingerichtet.

---

## Phase 0: Entscheidung und Verträge

**ADR-014: Rails-Frontend ersetzt Angular und BFF**
- Begründung der Migration (das Warum).
- Rails übernimmt die Rolle des BFF als Trust Anchor; ADR-010 bleibt im Prinzip gültig (Tokens nur serverseitig), die Implementierung wechselt.
- Ersetzt die Umsetzung von ADR-012 (Ort der Prüfung wandert von .NET nach Ruby), ADR-013 gilt sinngemäß weiter.
- ADR-011 (Angular-State) wird mit dem Cutover obsolet.
- Issuer `web`, eigener Schlüssel, Usage-Internal-Endpoints.

**OpenAPI-Specs als Dateien**
- Plans, Usage und Enforcement erzeugen ihre Spec beim Build (`Microsoft.Extensions.ApiDescription.Server`).
- Specs liegen unter `contracts/openapi/` im Repo.
- CI prüft, dass die committeten Specs dem Build entsprechen (Drift-Check).

**Definition of Done**
- [ ] ADR-014 accepted, ADR-Index im README ergänzt
- [ ] Drei Specs committet, Drift-Check grün

## Phase 1: Backend-Vorbereitung

Minimale, rückwärtskompatible Änderungen an den .NET-Services.

**Plans**
- `ValidIssuers` um `web` erweitern.
- Signaturschlüssel pro Issuer über `IssuerSigningKeyResolver` (`Internal:Keys:enforcement`, `Internal:Keys:bff`, `Internal:Keys:web`).
  Damit kann ein Leck auf einer Seite nicht genutzt werden, um sich als anderer Service auszugeben.

**Usage**
- Internal-Scheme analog zu Plans (Issuer `web`, eigener Schlüssel).
- `GET /internal/reports/usage/{tenantId}` unter `Policies.Internal`, gleiche Semantik wie `/api/reports/usage/{tenantId}`.
- Der bestehende Keycloak-Endpoint bleibt erhalten (analog ADR-012).

**Keycloak**
- Neuer confidential Client `metricgate-web` im Realm-Seed.
- Exakte Redirect-URIs und Post-Logout-URIs unter `https://localhost:7004` (PAR lehnt Wildcards ab; Entscheidung 6).
- Gleiche Realm-Rollen: `root-admin`, `reseller-admin`, `customer-admin`.

**Definition of Done**
- [ ] Bestehende Plans-Tests grün, neue Tests: `web`-Token akzeptiert, `web`-Token mit falschem Schlüssel abgelehnt, User-Token auf `/internal/*` abgelehnt
- [ ] Usage-Integrationstests für den neuen Internal-Endpoint
- [ ] Specs aktualisiert

## Phase 2: Walking Skeleton

Ein dünner Durchstich, end-to-end lauffähig, bevor Features entstehen.

**Projekt**
- Rails-App unter `src/Web/Rails`, ohne ActiveRecord-Datenbank.
- Dockerfile auf Basis des Rails-Defaults (non-root, Thruster), Healthcheck `/up`.
- Compose-Service `web-rails` im Profil `rails`, parallel zum Profil `v2`.
- TLS wie beim BFF über das gemountete Dev-Zertifikat, damit `Secure`-Cookies lokal funktionieren: Puma terminiert TLS, Host-Port 7004 (Entscheidungen 5 und 6).

**Auth und Session**
- Login über OIDC gegen `metricgate-web`, serverseitiger Code-Tausch.
- Tokens liegen ausschließlich in der Redis-Session; das Cookie enthält nur die Session-ID.
  Der Rails-CookieStore wird nicht verwendet, auch nicht verschlüsselt.
- Cookie: `HttpOnly`, `Secure`, `SameSite=Lax`; Rails-CSRF-Tokens für alle mutierenden Requests.
- Session-ID wird nach dem Login rotiert (Session Fixation).
- Token-Refresh just-in-time, mit Lock pro Session, damit parallele Turbo-Requests keine Race bei der Refresh-Token-Rotation auslösen.
- Fehlgeschlagener Refresh beendet die Session und leitet zum Login.
- Logout: Refresh-Token bei Keycloak widerrufen, Session löschen, RP-initiated Logout.
- Absolute und Idle-Session-Timeouts konfiguriert: 8 h absolut, 30 min idle (Entscheidung 7).

**Service-Clients (Grundgerüst)**
- `InternalJwt`: mintet pro Request ein HS256-Token (Issuer `web`, Audience pro Service, Lebensdauer 5 Minuten).
- Basis-Client mit Faraday:
  - Open- und Read-Timeout pro Service konfigurierbar.
  - Retries nur für idempotente GETs, mit Backoff.
  - `traceparent` und Request-ID werden weitergereicht.
  - Keine Token- oder Key-Inhalte in Logs.
- Zentrales ProblemDetails-Mapping auf eine Fehlerhierarchie:

  | Status | Ausnahme | UI-Verhalten |
  |---|---|---|
  | 400 / 422 | `ValidationError` | `errors` als Formularfehler am Feld |
  | 401 | `Unauthenticated` | Session beenden, neu einloggen |
  | 403 | `Forbidden` | Gesperrt-Zustand |
  | 404 | `NotFound` | Nicht-gefunden-Zustand |
  | 409 | `Conflict` | Konflikt mit Erklärung |
  | 5xx, Timeout, Verbindungsfehler | `Unavailable` | Fehlerzustand mit Retry |

- Rückgabewerte als unveränderliche Werttypen (`Data.define`), keine rohen Hashes in Views.

**Erste Seite**
- Subtree des eingeloggten Users lesen und anzeigen.

**CI**
- `dorny/paths-filter` um einen `rails`-Filter erweitern, Job im bestehenden Gate.
- Rubocop, Brakeman, Bundler-Audit, Tests, Docker-Build.

**Definition of Done**
- [ ] `docker compose --profile rails up -d` startet, Login, Subtree sichtbar, Logout
- [ ] Request-Tests für Login, Callback, Logout, abgelaufene Session, fehlgeschlagener Refresh
- [ ] Trace in Jaeger zeigt Rails → Plans als zusammenhängenden Trace
- [ ] CI-Job grün

## Phase 3: Autorisierung

Vor dem ersten mutierenden Feature, weil jedes Feature davon abhängt.

**Regel**
- Eine reine Funktion `SubtreeContainment.contains?(target:, root:, hierarchy:)`, ohne HTTP und ohne Seiteneffekte.
- Rollen identisch zu `Bff.Auth.Roles`: `RootAdminOnly`, `TenantAdmin`, `ResellerOrAbove`.

**Anwendung**
- Pundit-Policies pro Ressource (Tenant, Plan, Plan-Zuweisung, Usage-Report).
- `after_action :verify_authorized` in allen Controllern; eine vergessene Prüfung lässt den Test fehlschlagen.
- Hierarchiedaten kommen über einen eigenen Resolver aus Plans; Lese- und Mutationspfad teilen die Regel, nicht den Datenpfad ([ADR-013](adrs/013-subtree-containment.md)).
- Ablehnung ist ein 403, bevor ein Request an Plans oder Usage geht.

**Tests**
- Regel einmal erschöpfend: self, direct child, deepest descendant, sibling outside, ancestor outside, foreign tree.
- Pro Pfad: Lesen liefert keine fremden Knoten, Mutation auf fremdes Ziel ergibt 403 ohne Backend-Aufruf (WebMock prüft, dass kein Request rausging).
- Parität: Jeder Fall aus `Tests.Bff.Unit/Auth` und den `*AuthorizationTests` in `Tests.Bff.Integration` hat ein Ruby-Gegenstück; eine Mapping-Tabelle im Test-Ordner dokumentiert die Zuordnung.

**Definition of Done**
- [ ] Mapping-Tabelle vollständig, alle Fälle grün
- [ ] Kein Controller ohne `verify_authorized`

## Phase 4: Design-System

Vor den Feature-Seiten, damit jede Seite von Anfang an im Zielstil entsteht.
Details im Abschnitt [UI-Konzept](#ui-konzept-pixel-art).

**Definition of Done**
- [ ] Tokens in `@theme` definiert, Light- und Dark-Theme
- [ ] Primitives als ViewComponents mit Lookbook-Previews und Komponententests
- [ ] Sprites für alle definierten UI-Zustände vorhanden
- [ ] Kontrast-Check AA für alle Token-Kombinationen bestanden

## Phase 5: Funktionale Parität

Ein Feature pro PR, in dieser Reihenfolge.
Jede Zeile ist erst fertig, wenn alle UI-Zustände aus #187 abgebildet sind (laden, leer, Erfolg, Validierungsfehler, 401, 403, 404, 409, Backend nicht erreichbar).

| # | Angular-Komponente | BFF-Endpoint | Rails-Umsetzung |
|---|---|---|---|
| 1 | `tenant-nav` | `GET /api/subtree` | Hierarchie-Karte, Navigation per Turbo Frame |
| 2 | `tenant-create` | `POST /api/tenants` | Formular im Turbo Frame, Knoten erscheint per Turbo Stream |
| 3 | `tenant-move` | `PATCH /api/tenants/{id}/parent` | Ziel nur aus eigenem Subtree wählbar, Server prüft trotzdem |
| 4 | `plans`, `plan-form` | `GET/POST /api/plans`, `PATCH /api/plans/{id}` | Planliste und Formular |
| 5 | `plan-assign` | `POST /api/tenants/{id}/plan` | Zuweisung mit Ceiling-Prüfung und nicht-blockierender Overbooking-Warnung (ADR-002) |
| 6 | `plan-inheritance`, `effective-plans` | `GET /api/effective-plans` | Vererbungskette sichtbar |
| 7 | `check-demo` | `POST /api/check` | Demo-Key bleibt serverseitig, 503 außerhalb Development |
| 8 | `check-history` | (Client-State) | POST antwortet mit `turbo_stream`, der den Eintrag oben einfügt; kein Action Cable |

**Tests pro Feature**
- Request-Tests für Controller, inklusive Autorisierung.
- Komponententests für die ViewComponents.
- System-Test für den Happy Path und mindestens einen Fehlerpfad.
- Client-Tests gegen Fixtures, die gegen die committete OpenAPI-Spec validiert werden.

**Definition of Done**
- [ ] Alle acht Zeilen grün
- [ ] Integrations-Job in CI gegen den echten Compose-Stack (Entscheidung 4): Login über Keycloak, Tenant anlegen, Plan zuweisen, Check auslösen

## Phase 6: Cutover

**Kriterien**
- Paritätsmatrix vollständig grün.
- Autorisierungs-Mapping vollständig grün.
- Integrations-Job grün.

Sind alle Kriterien erfüllt, werden Angular und BFF sofort entfernt, ohne Parallelbetrieb.

**Ablösung**
- Angular (`src/Web/Admin`), BFF (`src/Bff`), `Tests.Bff.*` und das Compose-Profil `v2` entfernen.
- Issuer `bff` und dessen Schlüssel aus Plans entfernen.
- Keycloak-Client `metricgate-admin` entfernen.
- CI-Filter und Jobs für BFF und Angular entfernen.
- README, Scope-Dokumente und Runbook aktualisieren; ADR-011 als superseded markieren.

**Rollback**
- Das Entfernen geschieht in einem eigenen PR.
- Rollback ist ein `git revert` dieses PRs.

## Phase 7: Usage-Statistiken (neuer Scope)

Erst nach dem Cutover, weil es keine Parität ist, sondern eine neue Funktion.

- Usage-Report pro Tenant mit Subtree-Scope und Pagination über `/internal/reports/usage/{tenantId}`.
- Pundit-Policy: nur Tenants im eigenen Subtree.
- Charts serverseitig als SVG im Pixel-Stil, keine JS-Chart-Bibliothek.
- Tests wie in Phase 5, inklusive Autorisierung.

---

## UI-Konzept: Pixel-Art

### Leitidee

MetricGate ist ein Tor, und das Tor hat einen Wächter.
Die Oberfläche spielt mit Arcade- und Pixel-RPG-Motiven, bleibt aber ein Admin-Werkzeug: Daten und Aktionen sind immer klar lesbar, der Spaß sitzt in Zuständen, Übergängen und Metaphern.

### Metaphern pro Bereich

| Bereich | Darstellung |
|---|---|
| Rate-Limit-Demo | Automat: jeder Check ist eine eingeworfene Münze; der Token-Bucket ist ein Pixel-Eimer, der leerläuft und sich wieder füllt; bei Deny schließt sich das Tor mit "BLOCKED" |
| Quota | Segmentierte HP/XP-Leiste, Farbwechsel bei 80 % und 100 % |
| Hierarchie | Pixel-Karte oder -Baum: Root als Burg, Reseller als Laden, Customer als Haus; Subtree des gewählten Knotens hervorgehoben, übrige eigene Knoten ausgegraut (Entscheidung 11) |
| Pläne | Item-Karten mit Limits als Stat-Werten; Vererbung als Kette |
| Usage-Charts | Gestufte Balken, serverseitig als SVG |

### UI-Zustände als Sprites

| Zustand | Sprite |
|---|---|
| Laden | laufender Wächter (Sprite-Animation) |
| Leer | schlafender Wächter |
| Erfolg | Tor öffnet sich, kurzer Funkeneffekt |
| Validierungsfehler | Feld blinkt rot, Hinweis-Sprechblase |
| 401 | Schlüssel |
| 403 | verschlossene Tür |
| 404 | leere Karte |
| 409 | zwei Figuren am selben Tor |
| Backend nicht erreichbar | gekapptes Kabel, Retry-Button |

### Design-Tokens

- Eigene, begrenzte Palette mit 12 bis 16 Farben, als `@theme`-Tokens.
- Semantische Tokens (`--color-allow`, `--color-deny`, `--color-warn`, `--color-surface`, …) statt Rohfarben in Komponenten.
- 4-px-Raster für Abstände und Größen.
- `border-radius: 0` überall; Pixel-Rahmen über gestufte `box-shadow`s.
- Dark "CRT"-Theme als Default, Light-Theme gleichwertig.
- Scanline-Overlay dezent und abschaltbar.
- Theme- und Scanline-Schalter im Header, gespeichert in einem normalen Cookie, das der Server beim Rendern liest (Entscheidung 9).

### Typografie

- Pixelschrift nur für Headlines, Labels und Buttons ab 16 px: Pixelify Sans (Entscheidung 10).
- Fließtext, Tabellen und Zahlen in einer gut lesbaren Monospace: IBM Plex Mono, tabellarische Ziffern (Entscheidung 10).
- Alle Fonts selbst gehostet über Propshaft, kein externes CDN.

### Komponenten

ViewComponents als Primitives, jede mit Lookbook-Preview und Komponententest:
`PixelPanel`, `PixelButton`, `PixelInput`, `Meter`, `Sprite`, `StatusBadge`, `StateView` (rendert den passenden Zustand aus der Tabelle oben), `Dialog`, `Toast`.

### Assets

- Sprites selbst gezeichnet (Aseprite oder Piskel), Basisgröße 16×16 oder 32×32.
- Nur ganzzahlig skaliert, `image-rendering: pixelated`.
- Einfache Icons alternativ als SVG mit `shape-rendering: crispEdges`.
- Keine Assets, Figuren oder Paletten aus bestehenden Spielen.

### Bewegung und Sound

- Animationen über CSS `steps()` und Sprite-Sheets, kurz (unter 400 ms für Übergänge).
- `prefers-reduced-motion`: Animationen aus, Zustände bleiben statisch sichtbar.
- Sound-Effekte (Check erlaubt, Check abgelehnt, Erfolg), standardmäßig aus, Mute-Schalter im Header; die Einstellung liegt im selben Cookie wie Theme und Scanlines (Entscheidungen 8 und 9).

### Barrierefreiheit

- Kontrast WCAG AA für alle Token-Kombinationen.
- Allow/Deny und Status nie nur über Farbe, immer mit Icon und Text.
- Fokus-Ringe als deutliche Pixel-Outline, vollständige Tastaturbedienung.
- Sprites mit `alt`-Text oder `aria-hidden`, wenn rein dekorativ.
- Turbo-Stream-Updates in `aria-live`-Regionen.

### Sicherheit im Frontend

- Content Security Policy mit Nonces für Importmap und Inline-Skripte.
- Keine Token, Keys oder Secrets im HTML oder in Stimulus-Werten.

---

## Umsetzung

Der Plan ist in GitHub Issues überführt, eine Milestone pro Phase:

| Phase | Milestone | Issues |
|---|---|---|
| 0 | [M12: Rails Decision & Contracts](https://github.com/goldbarth/MetricGate/milestone/12) | #239 bis #241 |
| 1 | [M13: Backend Preparation for Rails](https://github.com/goldbarth/MetricGate/milestone/13) | #242 bis #244 |
| 2 | [M14: Rails Walking Skeleton](https://github.com/goldbarth/MetricGate/milestone/14) | #245 bis #255 |
| 3 | [M15: Rails Authorization](https://github.com/goldbarth/MetricGate/milestone/15) | #256 bis #258 |
| 4 | [M16: Pixel-Art Design System](https://github.com/goldbarth/MetricGate/milestone/16) | #259 bis #264 |
| 5 | [M17: Functional Parity](https://github.com/goldbarth/MetricGate/milestone/17) | #265 bis #273 |
| 6 | [M18: Cutover](https://github.com/goldbarth/MetricGate/milestone/18) | #274 |
| 7 | [M19: Usage Statistics](https://github.com/goldbarth/MetricGate/milestone/19) | #275 bis #276 |

Alle Issues tragen das Label [`rails`](https://github.com/goldbarth/MetricGate/labels/rails).
Die Issues sind auf Englisch und verweisen auf die [englische Fassung](plan-rails-frontend-en.md) dieses Plans.

---

## Risiken

| Risiko | Gegenmaßnahme |
|---|---|
| Autorisierungs-Bypass in Rails | Pundit mit `verify_authorized`, erschöpfende Regeltests, Paritäts-Mapping zu `Tests.Bff` |
| Refresh-Token-Race bei parallelen Requests | Lock pro Session beim Refresh |
| Vertragsdrift zwischen Rails und .NET | Committete Specs, Drift-Check, Fixture-Validierung |
| Pixel-Stil geht auf Kosten der Lesbarkeit | Pixelschrift nur für Headlines, Mono für Daten, Kontrast-Check |
