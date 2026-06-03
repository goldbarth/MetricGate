# Scope V2 — MetricGate: Admin-Frontend und Check-Pfad-Demo

## Kernziel

Ein Admin-Frontend für MetricGate, mit dem Tenant-Admins ihre Hierarchie und Pläne verwalten, plus ein Demo-Widget, das den sonst unsichtbaren Enforcement-Hot-Path sichtbar macht. V2.1 zieht einen vertikalen Slice (Hierarchie + Pläne) vollständig durch — Auth, Data-Fetching, State, Fehlerbehandlung und UI für genau diese Säulen, statt vier Säulen halb. API-Key-Verwaltung und Usage-Reports folgen in V2.2.

## Domänenkontext

Das Backend aus V1 stellt eine reine API-Oberfläche bereit (OpenAPI/Scalar). V2 gibt Tenant-Admins eine bediente Oberfläche für die fachlich anspruchsvollen Operationen: Subtree-Navigation in der Tenant-Hierarchie, Plan-Zuweisung mit Ceiling-Prüfung und Overbooking-Warnung. Der eigentliche Wert liegt nicht im CRUD, sondern in der korrekten UI-Abbildung der Domänenregeln — insbesondere der nicht-blockierenden Overbooking-Warnung (Banking-Modell, ADR-002) und der Subtree-Autorisierung.

> Das Frontend ist kein Selbstzweck. Es bildet ausschließlich ab, wofür das V1-Backend eine API hat. Der Schnitt folgt dem Backend, nicht der Optik.

---

## Architekturüberblick

### Auth- und Aggregations-Layer: BFF-Pattern

Das Frontend spricht nicht direkt mit Plans, Usage und Enforcement, sondern ausschließlich mit einem Backend-for-Frontend (BFF). Der BFF ist ein ASP.NET-Core-Prozess, der die OIDC-Tokens serverseitig hält; der Browser bekommt nur ein httpOnly-Secure-Cookie mit der Session. Damit entfällt die XSS-Token-Exfiltration als Angriffsklasse — relevant, weil das Admin-Panel echte Reseller-Rechte trägt (fremde Sub-Tenants verwalten, Pläne zuweisen).

Der BFF ist zugleich der Aggregations-Layer vor den drei Services. Richtung Backend nutzt er das bestehende Internal-JWT-Muster aus V1. Das beantwortet die Data-Fetching-Frage von selbst: kein direkter Frontend-Zugriff auf die einzelnen Services.

| Aspekt | Entscheidung |
|---|---|
| Pattern | Backend-for-Frontend (BFF) |
| Implementierung | Duende.BFF (Lizenz für kommerzielle Nutzung zu prüfen) |
| Topologie | Same-Origin — BFF serviert das Angular-Bundle |
| Cookie | httpOnly, Secure, SameSite |
| CSRF | Antiforgery-Pattern; Angular `HttpClient` liest XSRF-Cookie und setzt Header automatisch |
| Service-Auth | Internal JWT (BFF → Plans/Usage/Enforcement, wie V1) |

Diese Entscheidung schließt die im V1-Scope als verschoben notierte "Cookie auth integration" — sie war ursprünglich ein Required Feature.

### Frontend-Stack

| Belang | Technologie |
|---|---|
| Framework | Angular 21 / TypeScript |
| Reaktivität | Signal-first (`signal`, `computed`) |
| Data-Fetching | `httpResource` (stable seit Angular 21) für den Admin-Slice |
| Streams | RxJS gezielt für den Live-Verlauf im Demo-Widget |
| Change Detection | Zoneless |
| Build/Serving | `ng build` → statische Assets, vom BFF mit SPA-Fallback serviert |

**Reaktivitäts-Trennung (ADR-würdig):** Signals und `httpResource` für den Admin-Slice — die Subtree-Navigation mit abhängigen Ladezuständen ist genau der deklarative Fall, wo `httpResource` Parameter als Signals trackt und den Loader bei Änderung automatisch neu ausführt. RxJS bleibt dem Demo-Widget vorbehalten, wo ein Stream über Zeit (Request-Verlauf) den Zeitaspekt erfordert. Die Trennung folgt der fachlichen Natur der Teile, nicht dem Stil.

---

## Required Features

### V2.1 — Vertikaler Slice: Hierarchie + Pläne

#### Authentifizierung (BFF)

- OIDC-Login-Flow über den BFF gegen Keycloak (Redirect, Callback, Session-Cookie)
- Logout mit serverseitiger Session-Invalidierung
- Silent-Refresh serverseitig im BFF (Browser merkt nichts vom Token-Lebenszyklus)
- CSRF-Schutz auf allen state-ändernden Requests

#### Tenant-Hierarchie

- Subtree des eingeloggten Admins laden und navigieren (max. 3 Ebenen, adjacency list)
- Tenant anlegen mit Hierarchie-Validierung — die Backend-Fehlerfälle (Tiefe überschritten, Zyklus, Typ-Inkonsistenz) müssen im UI als saubere, verständliche Meldungen landen (ProblemDetails/RFC 9457 aus V1 auswerten)
- Tenant-Move-Operation mit Re-Validierung; UI macht die betroffene Subtree-Verschiebung sichtbar
- Plan-Vererbung entlang der Hierarchie visualisieren

#### Pläne und Zuweisungen

- Plan-Definition anlegen und bearbeiten (Limits, Rate-Limit-Kapazität, Refill-Rate)
- Plan einem Tenant zuweisen mit Ceiling-Check
- **Overbooking-Warnung (ADR-002) als nicht-blockierender Hinweis darstellen** — der Request gelingt und trägt eine Warnung; das UI darf dies nicht als Fehler behandeln. Dies ist die zentrale fachliche UI-Entscheidung des Slice.

### V2.1 — Check-Pfad-Demo-Widget

Konzeptionell getrennt vom Admin-Slice. Macht den Enforcement-Hot-Path greifbar.

- Läuft gegen `POST /check` der Enforcement-Service mit einem vorgeseedeten Demo-API-Key
- Zeigt Allow/Deny plus Reason je Request
- Zeigt den Counter-Stand (verbleibende Tokens im Bucket, Quota-Reststand)
- **Live-Verlauf über mehrere Requests** — sichtbar, wie Token-Bucket und Fixed-Window sich über die Zeit verhalten (RxJS-Stream)

**Abhängigkeiten dieses Widgets (explizit, keine stillen Annahmen):**

1. **Demo-Key:** Erweiterung des Keycloak-Realm-Seeds (`infra/keycloak/realm-export.json`) um einen vorgeseedeten Demo-API-Key. Infra-Aufgabe, kein Frontend. Nötig, weil die API-Key-Erstellung im UI erst V2.2 ist und der Plaintext-Key laut V1-Design nur einmal bei Erstellung erscheint.
2. **Counter-Reststand in der Check-Response:** Der Live-Verlauf setzt voraus, dass `/check` den Reststand mitliefert. Falls V1 nur Allow/Deny + Reason zurückgibt, ist dies eine kleine Backend-Ergänzung in V2 — dokumentierungspflichtig, nicht stillschweigend nachgezogen.

### V2.2 — verschoben

- API-Key-Verwaltung im UI (Erstellung mit Einmal-Anzeige des Plaintext-Keys, Rotation mit Grace-Period, Revoke)
- Usage-Reports-Ansicht mit Subtree-Scope und Pagination

---

## Explizite Non-Goals

- **Keine direkten Frontend→Service-Calls** — alles läuft über den BFF
- **Keine Tokens im Browser** — Session ausschließlich als httpOnly-Cookie
- **Kein SSR** — reine SPA, vom BFF statisch serviert (SSR ist keine fachliche Anforderung hier)
- **Keine API-Keys und Reports in V2.1** — bewusst nach V2.2 abgegrenzt
- **Kein eigenes Design-System** — pragmatische Komponenten-Bibliothek, Fokus liegt auf Domänen-UI, nicht auf visueller Differenzierung
- **Kein Cloud-Deployment** — wie V1 lokal via Docker Compose, BFF als zusätzlicher Service

---

## Build-Reihenfolge

### Phase 1: BFF-Fundament

- ASP.NET-Core-BFF-Projekt, Duende.BFF integriert
- OIDC-Flow gegen Keycloak (Login, Callback, Logout, Session-Cookie)
- CSRF/Antiforgery-Setup
- Internal-JWT-Weitergabe an Plans-Service (Reuse V1-Muster)
- Same-Origin-Serving eines Angular-Platzhalter-Bundles
- ADR-010: Frontend Authentication via BFF Pattern

### Phase 2: Angular-Grundgerüst und Hierarchie

- `ng new` mit Angular 21, zoneless, Signal-first
- Auth-Guard gegen BFF-Session, Login-/Logout-Anbindung
- Tenant-Subtree laden via `httpResource`, Subtree-Navigation
- Tenant-Anlage mit Hierarchie-Validierung und sauberer ProblemDetails-Auswertung

### Phase 3: Move und Pläne

- Tenant-Move-Operation im UI
- Plan-Definition und -Bearbeitung
- Plan-Zuweisung mit Ceiling-Check
- Overbooking-Warnung als nicht-blockierender Hinweis
- Plan-Vererbung visualisieren

### Phase 4: Demo-Widget

- Realm-Seed um Demo-Key erweitern (Infra)
- Ggf. `/check`-Response um Counter-Reststand ergänzen (Backend, falls nötig — dokumentieren)
- Widget gegen `/check`, Allow/Deny + Reason + Counter
- Live-Verlauf über RxJS-Stream

### Phase 5: Härtung und Dokumentation

- Integrationstests des Auth-Flows über den BFF
- Fehlerpfade im UI (Backend-down, 401/403/409/422)
- README-Ergänzung, ADRs final, Cross-Linking zu Scope V1

> **Reality-Check:** Was nie geopfert wird — der durchgezogene Auth-Flow und die korrekte Overbooking-Darstellung. Was verschiebbar ist (nach V2.2): das Demo-Widget, falls der Slice länger braucht.

---

## Dokumentation (geplante ADRs)

| #   | Thema |
|-----|---|
| 010 | Frontend Authentication via BFF Pattern (Duende, Same-Origin, CSRF) |
| 011 | Frontend State und Data-Fetching: Signals/`httpResource` vs. RxJS (optional eigenständig oder in 010 integriert) |

ADR-010 entsteht in Phase 1. Ob die State-/Data-Fetching-Entscheidung eine eigene ADR-011 verdient oder in den Scope bzw. ADR-010 einfließt, hängt vom Gewicht ab, das die Trennung in der Umsetzung bekommt.
