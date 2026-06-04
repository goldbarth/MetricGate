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

### #168 — Implement internal-JWT forwarding BFF → Plans
**Labels:** `bff`, `auth`

- Reuse the V1 internal-JWT service-to-service pattern
- BFF exchanges session for an internal JWT when calling Plans
- Proxy/forward endpoint for Plans admin API

**Acceptance criteria:**
- [ ] BFF calls Plans with a valid internal JWT
- [ ] Plans accepts the BFF as a legitimate caller
- [ ] Unauthenticated session cannot reach Plans through the BFF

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

### #176 — Implement tenant creation with hierarchy validation
**Labels:** `frontend`, `angular`, `api`

- Create-tenant form with parent selection
- Submit to BFF → Plans
- Parse ProblemDetails (RFC 9457) for depth/cycle/type errors into clear UI messages

**Acceptance criteria:**
- [ ] Valid creation succeeds and refreshes the subtree
- [ ] Depth-exceeded / cycle / type errors shown as comprehensible messages
- [ ] Form-level and field-level errors distinguished

---

## M9: Move & Plans

### #177 — Implement tenant move operation in the UI
**Labels:** `frontend`, `angular`, `api`

- Move action (re-parent a tenant)
- Submit to BFF → Plans with re-validation
- UI makes the affected subtree relocation visible

**Acceptance criteria:**
- [ ] Valid move succeeds and re-renders the tree
- [ ] Invalid move (depth/cycle) shows a clear error
- [ ] Affected subtree visibly relocated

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

---

### #179 — Implement plan assignment with ceiling check
**Labels:** `frontend`, `angular`, `api`

- Assign a plan to a tenant
- Surface the per-tenant ceiling check result
- Reject on ceiling violation with a clear message

**Acceptance criteria:**
- [ ] Valid assignment succeeds
- [ ] Ceiling violation rejected with a clear message
- [ ] Assignment reflected in the tenant view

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

## Summary

| Milestone                          | Issues    | Count |
|------------------------------------|-----------|-------|
| M7: BFF Foundation                 | #162–#170 | 9     |
| M8: Angular Scaffold & Hierarchy   | #171–#176 | 6     |
| M9: Move & Plans                   | #177–#181 | 5     |
| M10: Check-Path Demo Widget        | #182–#185 | 4     |
| M11: Hardening & Documentation     | #186–#188 | 3     |
| **Total**                          |           | **27** |
