# Scope V2 — MetricGate: Admin Frontend and Check-Path Demo

## Core goal

An admin frontend for MetricGate that lets tenant admins manage their hierarchy and plans, plus a demo widget that makes the otherwise-invisible enforcement hot path visible. V2.1 carries one vertical slice (hierarchy + plans) all the way through — auth, data fetching, state, error handling, and UI for exactly those pillars, rather than four pillars half-done. API key management and usage reports follow in V2.2.

## Domain context

The V1 backend exposes a pure API surface (OpenAPI/Scalar). V2 gives tenant admins an operated interface for the domain-heavy operations: subtree navigation in the tenant hierarchy, plan assignment with ceiling check and overbooking warning. The actual value is not in the CRUD but in correctly rendering the domain rules in the UI — especially the non-blocking overbooking warning (banking model, ADR-002) and subtree authorization.

> The frontend is not an end in itself. It renders only what the V1 backend has an API for. The cut follows the backend, not the optics.

---

## Architecture overview

### Auth and aggregation layer: BFF pattern

The frontend does not talk to Plans, Usage, and Enforcement directly; it talks exclusively to a Backend-for-Frontend (BFF). The BFF is an ASP.NET Core process that holds the OIDC tokens server-side; the browser receives only an httpOnly secure cookie carrying the session. This eliminates XSS token exfiltration as an attack class — relevant because the admin panel carries real reseller rights (managing foreign sub-tenants, assigning plans).

The BFF is also the aggregation layer in front of the three services. Toward the backend it uses the existing internal-JWT pattern from V1. This answers the data-fetching question on its own: no direct frontend access to the individual services.

| Aspect | Decision |
|---|---|
| Pattern | Backend-for-Frontend (BFF) |
| Implementation | Duende.BFF (license for commercial use to be checked) |
| Topology | Same-origin — BFF serves the Angular bundle |
| Cookie | httpOnly, Secure, SameSite |
| CSRF | Antiforgery pattern; Angular `HttpClient` reads the XSRF cookie and sets the header automatically |
| Service auth | Internal JWT (BFF → Plans/Usage/Enforcement, as in V1) |

This decision closes the "cookie auth integration" deferred in the V1 scope — it was originally a required feature.

### Frontend stack

| Concern | Technology |
|---|---|
| Framework | Angular 21 / TypeScript |
| Reactivity | Signal-first (`signal`, `computed`) |
| Data fetching | `httpResource` (stable as of Angular 21) for the admin slice |
| Streams | RxJS, targeted, for the live history in the demo widget |
| Change detection | Zoneless |
| Build/serving | `ng build` → static assets, served by the BFF with SPA fallback |

**Reactivity split (ADR-worthy):** Signals and `httpResource` for the admin slice — subtree navigation with dependent loading states is exactly the declarative case where `httpResource` tracks parameters as signals and re-runs the loader automatically on change. RxJS is reserved for the demo widget, where a stream over time (request history) requires the time aspect. The split follows the nature of the parts, not style.

---

## Required features

### V2.1 — Vertical slice: hierarchy + plans

#### Authentication (BFF)

- OIDC login flow through the BFF against Keycloak (redirect, callback, session cookie)
- Logout with server-side session invalidation
- Silent refresh server-side in the BFF (the browser is unaware of the token lifecycle)
- CSRF protection on all state-changing requests

#### Tenant hierarchy

- Load and navigate the logged-in admin's subtree (max 3 levels, adjacency list)
- Create tenant with hierarchy validation — the backend error cases (depth exceeded, cycle, type inconsistency) must land in the UI as clean, comprehensible messages (parse the ProblemDetails/RFC 9457 from V1)
- Tenant move operation with re-validation; the UI makes the affected subtree relocation visible
- Visualize plan inheritance along the hierarchy

#### Plans and assignments

- Create and edit plan definitions (limits, rate-limit capacity, refill rate)
- Assign a plan to a tenant with ceiling check
- **Render the overbooking warning (ADR-002) as a non-blocking notice** — the request succeeds and carries a warning; the UI must not treat this as an error. This is the central domain UI decision of the slice.

### V2.1 — Check-path demo widget

Conceptually separate from the admin slice. Makes the enforcement hot path tangible.

- Runs against `POST /check` on the Enforcement service with a pre-seeded demo API key
- Shows Allow/Deny plus reason per request
- Shows the counter state (remaining tokens in the bucket, remaining quota)
- **Live history across multiple requests** — visualizes how the token bucket and fixed window behave over time (RxJS stream)

**Dependencies of this widget (explicit, no silent assumptions):**

1. **Demo key:** Extend the Keycloak realm seed (`infra/keycloak/realm-export.json`) with a pre-seeded demo API key. Infra task, not frontend. Required because UI key creation is deferred to V2.2 and the plaintext key, per V1 design, appears only once at creation.
2. **Counter remaining state in the check response:** The live history requires that `/check` returns the remaining state. If V1 returns only Allow/Deny + reason, this is a small backend addition in V2 — to be documented, not pulled in silently.

### V2.2 — deferred

- API key management in the UI (creation with one-time plaintext-key display, rotation with grace period, revoke)
- Usage reports view with subtree scope and pagination

---

## Explicit non-goals

- **No direct frontend→service calls** — everything goes through the BFF
- **No tokens in the browser** — session as an httpOnly cookie only
- **No SSR** — pure SPA, served statically by the BFF (SSR is not a domain requirement here)
- **No API keys and reports in V2.1** — deliberately deferred to V2.2
- **No bespoke design system** — a pragmatic component library; focus is the domain UI, not visual differentiation
- **No cloud deployment** — like V1, local via Docker Compose, BFF as an additional service

---

## Build order

### Phase 1: BFF foundation

- ASP.NET Core BFF project, Duende.BFF integrated
- OIDC flow against Keycloak (login, callback, logout, session cookie)
- CSRF/antiforgery setup
- Internal-JWT forwarding to the Plans service (reuse the V1 pattern)
- Same-origin serving of an Angular placeholder bundle
- ADR-010: Frontend Authentication via BFF Pattern

### Phase 2: Angular scaffold and hierarchy

- `ng new` with Angular 21, zoneless, signal-first
- Auth guard against the BFF session, login/logout wiring
- Load tenant subtree via `httpResource`, subtree navigation
- Tenant creation with hierarchy validation and clean ProblemDetails handling

### Phase 3: Move and plans

- Tenant move operation in the UI
- Plan definition and editing
- Plan assignment with ceiling check
- Overbooking warning as a non-blocking notice
- Visualize plan inheritance

### Phase 4: Demo widget

- Extend the realm seed with a demo key (infra)
- If needed, extend the `/check` response with counter remaining state (backend, if necessary — document it)
- Widget against `/check`, Allow/Deny + reason + counter
- Live history via RxJS stream

### Phase 5: Hardening and documentation

- Integration tests of the auth flow through the BFF
- UI error paths (backend down, 401/403/409/422)
- README addition, ADRs finalized, cross-linking to Scope V1

> **Reality check:** What is never sacrificed — the fully carried-through auth flow and the correct overbooking rendering. What is deferrable (to V2.2): the demo widget, if the slice takes longer.

---

## Documentation (planned ADRs)

| #   | Topic |
|-----|---|
| 010 | Frontend Authentication via BFF Pattern (Duende, same-origin, CSRF) |
| 011 | Frontend state and data fetching: Signals/`httpResource` vs. RxJS (optionally standalone or folded into 010) |

ADR-010 is created in Phase 1. Whether the state/data-fetching decision warrants a standalone ADR-011 or folds into the scope or ADR-010 depends on the weight the split takes on in implementation.
