# MetricGate V2 — GitHub Issues & Milestones

Continuation of the V1 issue plan. V1 closed at M6; V2.1 picks up at M7. Scope: vertical slice (hierarchy + plans) carried fully through, plus the check-path demo widget. API key management and usage reports are deferred to V2.2.

## Milestones

| Milestone                          | Description                                                          |
| ---------------------------------- | -------------------------------------------------------------------- |
| **M7: BFF Foundation**             | ASP.NET Core BFF, Duende, OIDC flow, CSRF, same-origin serving, ADR-010 |
| **M8: Angular Scaffold & Hierarchy** | `ng new` (A21, zoneless), auth guard, subtree via `httpResource`, tenant create |
| **M9: Move & Plans**               | Tenant move, plan CRUD, ceiling check, overbooking notice, inheritance |
| **M10: Check-Path Demo Widget**    | Realm-seed demo key, `/check` widget, counter + RxJS live history    |
| **M11: Hardening & Documentation** | Auth-flow integration tests, UI error paths, README, ADRs            |

---

## New labels (V2)

V1 labels remain. The following are added for the frontend tier.

| Label        | Color   | Description                          |
|--------------|---------|--------------------------------------|
| `frontend`   | #5319E7 | Angular frontend work                |
| `bff`        | #0E8A16 | Backend-for-Frontend layer           |
| `angular`    | #DD0031 | Angular-specific implementation      |

Existing V1 labels reused here: `setup`, `auth`, `api`, `documentation`, `testing`, `caching`, `enforcement`, `plans`.

---

## M7: BFF Foundation

### #162 — Initialize BFF project (ASP.NET Core)
**Labels:** `setup`, `bff`

- Create `src/Bff` ASP.NET Core project
- Add to `MetricGate.slnx`
- Wire into Docker Compose as an additional service
- Health check endpoint

**Acceptance criteria:**
- [ ] `dotnet build` succeeds
- [ ] BFF starts in Docker Compose
- [ ] `/health` returns Healthy

---

### #163 — Integrate Duende.BFF
**Labels:** `bff`, `auth`

- Add Duende.BFF package
- License is settled: Duende's development/personal license is free and unlimited for this context (non-commercial portfolio repo) — record this as the rationale in ADR-010
- Configure the basic BFF middleware pipeline

**Acceptance criteria:**
- [ ] Duende.BFF integrated and middleware registered
- [ ] License rationale documented in ADR-010 (free dev/personal use)
- [ ] Hand-rolled ASP.NET Core OIDC recorded in ADR-010 as the rejected alternative (Duende is more mature; license fits)

---

### #164 — Implement OIDC login flow through BFF against Keycloak
**Labels:** `bff`, `auth`

- Authorization code flow with PKCE, server-side
- Redirect to Keycloak, handle callback
- Establish session, issue httpOnly secure cookie
- Tokens held server-side only

**Acceptance criteria:**
- [ ] Login redirects to Keycloak and back
- [ ] Session cookie is httpOnly + Secure + SameSite
- [ ] No token material reaches the browser

---

### #165 — Implement logout with server-side session invalidation
**Labels:** `bff`, `auth`

- Logout endpoint clears server session
- Optional: OIDC end-session (RP-initiated logout) against Keycloak
- Cookie cleared on response

**Acceptance criteria:**
- [ ] Logout invalidates the server session
- [ ] Subsequent requests are unauthenticated
- [ ] Cookie removed

---

### #166 — Implement silent token refresh server-side
**Labels:** `bff`, `auth`

- Refresh tokens managed in the BFF, transparent to the browser
- Refresh on expiry before forwarding requests
- Handle refresh failure (force re-login)

**Acceptance criteria:**
- [ ] Expired access token refreshed without browser involvement
- [ ] Refresh failure results in clean 401 to the frontend
- [ ] No refresh token exposed to the browser

---

### #167 — Implement CSRF / antiforgery protection
**Labels:** `bff`, `auth`

- Antiforgery on all state-changing requests
- X-CSRF header required on mutating requests
- BFF rejects requests without the header

**Acceptance criteria:**
- [ ] State-changing request without valid antiforgery token is rejected
- [ ] The Angular interceptor sets Duende's X-CSRF header on mutating requests; BFF rejects requests without the header
- [ ] GET requests unaffected

---

### #168 — Establish internal-JWT edge auth BFF → Plans (no executing proxy yet)
**Labels:** `bff`, `auth`

Builds the BFF → Plans edge authentication only. Does NOT add an executing
forward endpoint, and explicitly does NOT add a generic pass-through proxy
(e.g. `/api/plans/{**path}`). Rationale: until user authorization (roles +
subtree, ADR-012) is enforced at the BFF, a session-gated pass-through is an
authorization gap — any logged-in user could trigger arbitrary Plans `/api`
operations carrying an Internal JWT that Plans executes on service trust.
The mechanism (Internal JWT) must not exist without its control (BFF authz).

The first executing forward endpoint is built in M8, together with the BFF
authorization layer and the first concrete admin route (tenant creation).

- Reuse the V1 internal-JWT service-to-service pattern (issuer `bff`, audience `plans`)
- BFF mints an internal JWT for the Plans call; mint + handler + typed client
- Plans accepts the BFF as a legitimate Internal-scheme caller
- Verify the edge against an Internal-scheme-protected endpoint — preferably
  `/internal/resolve` (ADR-009) if usable as a verification call without side
  effects, otherwise a minimal dedicated Internal echo/health endpoint behind
  the Internal scheme

**Acceptance criteria:**
- [ ] BFF mints a valid internal JWT (issuer `bff`, audience `plans`)
- [ ] Plans accepts the BFF call under the Internal scheme
- [ ] Call without a logged-in session is rejected
- [ ] No generic Plans `/api` proxy in this issue (explicitly out of scope)
- [ ] Edge is verified against an Internal-scheme-protected endpoint, not an unprotected admin route
- [ ] Executing forward endpoint noted as M8 work (alongside BFF authz)

---

### #169 — Configure same-origin serving of the Angular bundle
**Labels:** `bff`, `setup`

- Serve static assets from the Angular `dist/` output
- SPA fallback routing (deep links resolve to `index.html`)
- API routes and static routes coexist on one origin

**Acceptance criteria:**
- [ ] Angular placeholder bundle served from the BFF
- [ ] Deep-link refresh does not 404
- [ ] API and static served from the same origin

---

### #170 — Write ADR-010: Frontend Authentication via BFF Pattern
**Labels:** `documentation`

- Document BFF over SPA-with-token rationale (XSS attack surface)
- Duende vs. hand-rolled OIDC trade-off and license consideration
- Same-origin topology, CSRF handling
- Stored in `docs/adrs/010-frontend-auth-bff.md`

**Acceptance criteria:**
- [ ] ADR follows the established format
- [ ] Rejected option (hand-rolled / SPA-PKCE) documented with trade-offs

---

## M8: Angular Scaffold & Hierarchy

### #171 — Scaffold Angular 21 app (zoneless, signal-first)
**Labels:** `frontend`, `angular`, `setup`

- `ng new` with Angular 21
- Zoneless change detection enabled
- Verify `httpResource` is stable in the installed version
- Base routing and app shell

**Acceptance criteria:**
- [ ] App builds and serves via the BFF
- [ ] Zoneless configured
- [ ] `httpResource` availability confirmed

---

### #172 — Implement auth guard against BFF session
**Labels:** `frontend`, `angular`, `auth`

- Route guard checks BFF session state
- Redirect to login when unauthenticated
- Surface authenticated user context to the app

**Acceptance criteria:**
- [ ] Protected routes redirect when no session
- [ ] Authenticated user reaches the app shell
- [ ] User context available to components

---

### #173 — Implement login/logout wiring
**Labels:** `frontend`, `angular`, `auth`

- Login triggers BFF redirect flow
- Logout calls BFF logout endpoint
- UI reflects auth state

**Acceptance criteria:**
- [ ] Login button initiates the flow
- [ ] Logout clears session and updates UI
- [ ] Auth state reactive (signal-based)

---

### #174 — Load tenant subtree via httpResource
**Labels:** `frontend`, `angular`, `api`

- `httpResource` keyed on the selected tenant signal
- Loader re-runs automatically on selection change
- Loading and error states surfaced

**Acceptance criteria:**
- [ ] Subtree loads for the logged-in admin
- [ ] Changing the selected tenant re-fetches automatically
- [ ] Loading/error states visible

---

### #175 — Implement subtree navigation UI
**Labels:** `frontend`, `angular`

- Tree/breadcrumb navigation across max 3 levels
- Reflects adjacency-list hierarchy
- Selecting a node drives the dependent views

**Acceptance criteria:**
- [ ] Navigation reflects the actual hierarchy
- [ ] Max-depth structure handled
- [ ] Selection state is reactive

---

### #176a — Implement BFF user-authorization layer (roles + subtree)
**Labels:** `bff`, `auth`, `frontend`

- Resolve the logged-in user's roles and tenant from the BFF session
- Resolve the caller's subtree (authoritative source is Plans; via internal endpoint or cached resolution — implementation detail per ADR-012)
- Provide a reusable check applied before forwarding any mutating admin action: role gate + subtree containment of the target resource
- A failed check returns 403 at the BFF; no Plans call is made
- This is the single enforcement point for admin operations (ADR-012) — harden and test to the V1 Plans-handler standard (#15)
  
**Acceptance criteria:**
- [ ] BFF resolves caller roles and subtree from the session
- [ ] Reusable authorization check available to proxy routes
- [ ] Role-gate and subtree-containment both enforced
- [ ] Failed check returns 403 without calling Plans
- [ ] Integration tests cover: in-subtree allow, out-of-subtree 403, insufficient-role 403

### #176b — Implement tenant creation with hierarchy validation
**Labels:** `frontend`, `angular`, `api`

- Create-tenant form with parent selection
- Submit to BFF → Plans
- Parse ProblemDetails (RFC 9457) for depth/cycle/type errors into clear UI messages
- BFF enforces user authorization before forwarding: the logged-in user's role (`ResellerOrAbove`) and subtree are checked at the BFF; the chosen parent must lie within the caller's subtree (ADR-012)
- Only after the BFF authorization check passes is Plans called with a pure Internal JWT (issuer `bff`, no user claims)

**Acceptance criteria:**
- [ ] Valid creation succeeds and refreshes the subtree
- [ ] Depth-exceeded / cycle / type errors shown as comprehensible messages
- [ ] Form-level and field-level errors distinguished
- [ ] BFF rejects a creation whose parent is outside the caller's subtree with 403, before any Plans call
- [ ] BFF rejects a caller lacking the required role with 403
- [ ] Authorized creation forwards to Plans with the Internal JWT and succeeds
- [ ] Integration test: reseller cannot create a tenant under a foreign subtree (403) — parity with V1 Plans test (#15)

---

## M9: Move & Plans

### #177 — Implement tenant move operation in the UI
**Labels:** `frontend`, `angular`, `api`

- Move action (re-parent a tenant)
- Submit to BFF → Plans with re-validation
- UI makes the affected subtree relocation visible
- BFF enforces authorization on **both** ends of the move: the moved tenant and the target parent must both lie within the caller's subtree (ADR-012). A move that would pull a tenant out of, or into, a foreign subtree is rejected at the BFF
- Plans is called with a pure Internal JWT only after the BFF check passes

**Acceptance criteria:**
- [ ] Valid move succeeds and re-renders the tree
- [ ] Invalid move (depth/cycle) shows a clear error
- [ ] Affected subtree visibly relocated
- [ ] BFF rejects a move where the moved tenant is outside the caller's subtree with 403
- [ ] BFF rejects a move whose target parent is outside the caller's subtree with 403
- [ ] Authorized move forwards to Plans and re-renders the tree
- [ ] Integration test: reseller cannot move a tenant across subtree boundaries (403)

---

### #178 — Implement plan definition create/edit
**Labels:** `frontend`, `angular`, `api`

- Form for limits, rate-limit capacity, refill rate
- Create and edit flows
- Validation surfaced from backend

**Acceptance criteria:**
- [ ] Plan create succeeds
- [ ] Plan edit updates limits
- [ ] Backend validation errors shown
- [ ] BFF enforces `RootAdminOnly` before forwarding plan-definition create/edit; a non-root caller is rejected with 403 before any Plans call
- [ ] Integration test: a reseller (non-root) cannot create or edit a plan definition (403)

---

### #179 — Implement plan assignment with ceiling check
**Labels:** `frontend`, `angular`, `api`

- Assign a plan to a tenant
- Surface the per-tenant ceiling check result
- Reject on ceiling violation with a clear message
- BFF enforces authorization before forwarding: the target tenant must lie within the caller's subtree, and the caller must hold the assigning role (ADR-012)
- The per-tenant ceiling check remains Plans' responsibility (domain rule); the BFF authorization check (may this user assign to this tenant at all?) is distinct from and precedes it

**Acceptance criteria:**
- [ ] Valid assignment succeeds
- [ ] Ceiling violation rejected with a clear message
- [ ] Assignment reflected in the tenant view
- [ ] BFF rejects assignment to a tenant outside the caller's subtree with 403, before any Plans call
- [ ] Authorized assignment forwards to Plans; ceiling violation is then surfaced from Plans as before
- [ ] Integration test: reseller cannot assign a plan to a foreign tenant (403)

---

### #180 — Render overbooking warning as non-blocking notice
**Labels:** `frontend`, `angular`

- Detect the overbooking warning in the assignment response
- Render as a non-blocking notice — the request succeeded
- Must NOT be treated as an error (banking model, ADR-002)

**Acceptance criteria:**
- [ ] Overbooking response shows a success state plus a warning
- [ ] Warning is visually distinct from an error
- [ ] Assignment is persisted despite the warning

---

### #181 — Visualize plan inheritance along the hierarchy
**Labels:** `frontend`, `angular`

- Show effective plan and where limits derive from the parent
- Make inheritance legible across the subtree

**Acceptance criteria:**
- [ ] Effective plan shown per tenant
- [ ] Inherited vs. own limits distinguishable
- [ ] Consistent with backend resolution

---

## M10: Check-Path Demo Widget

### #182 — Extend Keycloak realm seed with a demo API key
**Labels:** `setup`, `enforcement`

- Add a pre-seeded demo API key to `infra/keycloak/realm-export.json` (or seed path)
- Key usable by the demo widget against `/check`
- Document the seeded key in the README

**Acceptance criteria:**
- [ ] Demo key present after Compose startup
- [ ] Key is accepted by the Enforcement check API
- [ ] Documented for reviewers

---

### #183 — Ensure /check returns counter remaining state
**Labels:** `enforcement`, `api`

- Verify whether `/check` already returns remaining tokens / quota
- If not, extend the response with remaining state
- Document the addition (it is a V2 backend change)

**Acceptance criteria:**
- [ ] Check response includes remaining bucket tokens and quota remainder
- [ ] Change documented if newly added
- [ ] Backward-compatible with V1 consumers

---

### #184 — Implement demo widget against /check
**Labels:** `frontend`, `angular`, `enforcement`

- Widget sends requests to `/check` via the BFF using the demo key
- Display Allow/Deny plus reason per request
- Display counter state (remaining tokens, remaining quota)

**Acceptance criteria:**
- [ ] Allow and Deny both render with reason
- [ ] Counter state shown per response
- [ ] Errors handled gracefully

---

### #185 — Implement live history over requests (RxJS stream)
**Labels:** `frontend`, `angular`

- Accumulate request results as a stream over time
- Visualize token-bucket refill and fixed-window behavior across requests
- RxJS for the time-dimensioned part (per ADR-011 / scope split)

**Acceptance criteria:**
- [ ] History accumulates across multiple requests
- [ ] Bucket refill visible over time
- [ ] Window reset visible at boundary

---

## M11: Hardening & Documentation

### #186 — Integration tests for the auth flow through the BFF
**Labels:** `bff`, `testing`

- Login, callback, session, logout
- CSRF rejection path
- Refresh-failure path

**Acceptance criteria:**
- [ ] Happy-path auth flow tested
- [ ] CSRF rejection tested
- [ ] Refresh failure tested
- [ ] Subtree-isolation 403 cases covered at the BFF (parity with V1 Plans tests #15)

---

### #187 — UI error-path coverage
**Labels:** `frontend`, `testing`

- Backend down, 401, 403, 409, 422 handled in the UI
- Consistent error presentation
- No unhandled rejections

**Acceptance criteria:**
- [ ] Each status code produces a defined UI state
- [ ] Backend-down degrades gracefully
- [ ] No silent failures

---

### #188 — README and documentation update
**Labels:** `documentation`

- Add V2 section to README (BFF, frontend, demo widget)
- Finalize ADR-010 (and ADR-011 if standalone)
- Cross-link Scope V1, Scope V2, ADRs
- Document the demo key and run instructions

**Acceptance criteria:**
- [ ] README explains how to run the frontend and BFF
- [ ] All internal links work
- [ ] ADRs referenced and present

---

### #189 — Make the containerized BFF functional in Docker Compose (not just /health)
**Labels:** `bff`, `setup`, `infra`

#162 only required the BFF to start in Compose and answer `/health` — which it does. But the
`bff` Compose service is **not wired for the actual flow**: it sets no `Oidc__Authority` or
`PlansClient__BaseUrl`, so inside the container those fall back to `localhost` (the BFF itself,
not `keycloak` / `plans-api`), and it runs HTTP-only, which breaks the OIDC `Secure` /
`SameSite=None` correlation cookies. Today the login flow only works with the BFF run **locally**
on HTTPS `:7003`; the container cannot complete a login.

- Set `Oidc__Authority` (→ `http://keycloak:8080/realms/metricgate`), `Oidc__ClientId/ClientSecret`,
  and `PlansClient__BaseUrl` (→ `http://plans-api:8080`) on the `bff` service, matching the other services
- Terminate TLS for the BFF (dev cert in-container or a reverse proxy) so the OIDC cookies work; the
  Keycloak realm redirect URIs must match the BFF's external origin
- Verify a full browser login against the Compose stack, not only `/health`

**Acceptance criteria:**
- [ ] The `bff` Compose service reaches Keycloak and Plans by service name (no `localhost` fallback)
- [ ] A login completes end-to-end against `docker compose up` (cookies survive the round trip)
- [ ] The realm redirect URIs match the containerized BFF origin

---

### #190 — Local-run ergonomics: Plans port alignment, EF migration step, dev tenant seed
**Labels:** `setup`, `infra`, `documentation`

Friction found while doing a first local overview, worth removing so the stack is runnable without tribal knowledge:

- **Port mismatch.** The BFF expects Plans at `:5000` (the Compose `plans-api` host port, per `appsettings.Development.json` `PlansClient:BaseUrl`), but a locally-run Plans uses `:5202` (its `launchSettings`). Align them — e.g. set the Plans local http profile to `5000`, or document the `PlansClient__BaseUrl=http://localhost:5202` override.
- **No auto-migrate.** `Plans.Api` does not apply EF migrations on startup; the DB must be migrated manually (`dotnet ef database update …`). Either auto-migrate in Development or document it as a required first step.
- **No dev tenant seed + fixed realm GUIDs.** There is no Plans seed, and the realm pins `tenant_id` values (`…0001` reseller-acme, `…0002` customer-beta) that the create API cannot reproduce (it generates new GUIDs). Provide a dev seed (SQL or a seeder) that creates a small hierarchy matching those GUIDs so the subtree and create flow are demonstrable.

**Acceptance criteria:**
- [ ] Plans' local port and the BFF's expected `PlansClient:BaseUrl` agree (or the override is documented)
- [ ] Applying the schema for a local run is automatic or clearly documented
- [ ] A documented dev seed yields a visible subtree for the seeded admin users

---

## Summary

| Milestone                          | Issues    | Count |
|------------------------------------|-----------|-------|
| M7: BFF Foundation                 | #162–#170 | 9     |
| M8: Angular Scaffold & Hierarchy   | #171–#176 | 6     |
| M9: Move & Plans                   | #177–#181 | 5     |
| M10: Check-Path Demo Widget        | #182–#185 | 4     |
| M11: Hardening & Documentation     | #186–#190 | 5     |
| **Total**                          |           | **29** |
