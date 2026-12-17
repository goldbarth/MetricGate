# MetricGate: Ruby on Rails Frontend

[Deutsche Fassung](plan-rails-frontend-de.md)

## Goal

Replace Angular and the ASP.NET Core BFF with a Rails application using Hotwire.
The three .NET services stay functionally unchanged.
The result should not only be functionally equivalent but have its own playful pixel-art interface.

Why we migrate is justified in ADR-014 (Phase 0), before any code is written.

## Architecture principle

Rails takes over presentation, orchestration of API calls, session management **and user authorization**.
Business logic and business data stay entirely in the .NET services.

Like the BFF today, Rails is therefore the only place that checks whether a user may perform an action ([ADR-012](adrs/012-bff-user-authorization.md)).
Plans and Usage only see the service identity on `/internal/*`.
A bug in Rails authorization is therefore a complete bypass of subtree isolation.
The check is hardened and tested to V1/BFF level.

## Decisions made

| # | Decision | Consequence |
|---|---|---|
| 1 | Rails is the trust anchor for user authorization | Role gate and containment rule are ported to Ruby, with test parity to `Tests.Bff` |
| 2 | Usage gets `/internal/*` endpoints | Small backend change in Usage; usage statistics are new scope after parity |
| 3 | Separate issuer `web` with its own secret | Plans and Usage resolve the signing key per issuer; `bff` is removed at cutover |
| 4 | The integration job runs against the real Compose stack | Login through the real Keycloak with the seeded users; `Tests.Bff.Integration` is a template only for the covered flow, not for the mechanics (it runs in-process with fakes) |
| 5 | Puma terminates TLS locally | The image keeps Thruster as its default command; the Compose service starts Puma with a PEM certificate and key generated at container start from the mounted `.pfx` (Thruster only supports TLS via Let's Encrypt) |
| 6 | Rails runs locally at `https://localhost:7004` | Exact redirect and post-logout URIs for `metricgate-web`; runs in parallel with the BFF on 7003 |
| 7 | Session timeouts: 8 h absolute, 30 min idle | Configurable via environment variables; these values are the defaults |
| 8 | Sound effects are in scope | Muted by default, mute toggle in the header |
| 9 | Theme, scanlines and sound via header toggles, stored in a plain cookie | The server reads the cookie and renders the correct theme right away, without flicker; not in the session cookie |
| 10 | Fonts: Pixelify Sans and IBM Plex Mono | Pixelify Sans for headlines, labels and buttons; IBM Plex Mono for body text, tables and numbers |
| 11 | "Rest greyed out" on the hierarchy map means the user's own nodes outside the selected node | Foreign nodes are never loaded or shown (read-path rule from Phase 3) |
| 12 | Tracking via milestones M12 to M19 (one per phase) and the label `rails` | See section [Implementation](#implementation) |

Decisions 4 to 12 were made on 2026-12-17 while converting the plan into GitHub issues.

## Stack

| Concern | Technology |
|---|---|
| Framework | Current stable Ruby and Rails version, pinned |
| Frontend | Hotwire (Turbo, Stimulus), Importmap, Propshaft |
| Styling | `tailwindcss-rails` (Tailwind v4, `@theme` tokens) |
| Components | ViewComponent, Lookbook for previews |
| Auth | `omniauth_openid_connect` (Authorization Code + PKCE), `omniauth-rails_csrf_protection` |
| Authorization | Pundit with `verify_authorized` |
| Session store | Redis (existing instance, own DB number and key prefix) |
| HTTP clients | Faraday with explicit timeouts |
| Observability | OpenTelemetry Ruby → Jaeger, structured logs (Lograge) |
| Tests | Minitest, Capybara + Cuprite, WebMock, `json_schemer` |
| Quality | `rubocop-rails-omakase`, `brakeman`, `bundler-audit` |

Rails gets no business database of its own.
Solid Queue, Solid Cache and Solid Cable are not set up.

---

## Phase 0: Decision and contracts

**ADR-014: Rails frontend replaces Angular and the BFF**
- Rationale for the migration (the why).
- Rails takes over the BFF's role as trust anchor; ADR-010 stays valid in principle (tokens only server-side), the implementation changes.
- Replaces the implementation of ADR-012 (the place of the check moves from .NET to Ruby); ADR-013 continues to apply analogously.
- ADR-011 (Angular state) becomes obsolete with the cutover.
- Issuer `web`, own key, Usage internal endpoints.

**OpenAPI specs as files**
- Plans, Usage and Enforcement generate their spec at build time (`Microsoft.Extensions.ApiDescription.Server`).
- Specs live under `contracts/openapi/` in the repo.
- CI checks that the committed specs match the build (drift check).

**Definition of Done**
- [ ] ADR-014 accepted, ADR index in the README updated
- [ ] Three specs committed, drift check green

## Phase 1: Backend preparation

Minimal, backward-compatible changes to the .NET services.

**Plans**
- Add `web` to `ValidIssuers`.
- Signing key per issuer via `IssuerSigningKeyResolver` (`Internal:Keys:enforcement`, `Internal:Keys:bff`, `Internal:Keys:web`).
  This way a leak on one side cannot be used to impersonate another service.

**Usage**
- Internal scheme analogous to Plans (issuer `web`, own key).
- `GET /internal/reports/usage/{tenantId}` under `Policies.Internal`, same semantics as `/api/reports/usage/{tenantId}`.
- The existing Keycloak endpoint is kept (analogous to ADR-012).

**Keycloak**
- New confidential client `metricgate-web` in the realm seed.
- Exact redirect URIs and post-logout URIs under `https://localhost:7004` (PAR rejects wildcards; decision 6).
- Same realm roles: `root-admin`, `reseller-admin`, `customer-admin`.

**Definition of Done**
- [ ] Existing Plans tests green, new tests: `web` token accepted, `web` token with wrong key rejected, user token on `/internal/*` rejected
- [ ] Usage integration tests for the new internal endpoint
- [ ] Specs updated

## Phase 2: Walking skeleton

A thin slice, runnable end to end, before features are built.

**Project**
- Rails app under `src/Web/Rails`, without an ActiveRecord database.
- Dockerfile based on the Rails default (non-root, Thruster), healthcheck `/up`.
- Compose service `web-rails` in profile `rails`, parallel to profile `v2`.
- TLS like the BFF via the mounted dev certificate, so that `Secure` cookies work locally: Puma terminates TLS, host port 7004 (decisions 5 and 6).

**Auth and session**
- Login via OIDC against `metricgate-web`, server-side code exchange.
- Tokens live exclusively in the Redis session; the cookie only contains the session ID.
  The Rails CookieStore is not used, not even encrypted.
- Cookie: `HttpOnly`, `Secure`, `SameSite=Lax`; Rails CSRF tokens for all mutating requests.
- Session ID is rotated after login (session fixation).
- Just-in-time token refresh, with a lock per session, so that parallel Turbo requests do not cause a race during refresh-token rotation.
- A failed refresh ends the session and redirects to login.
- Logout: revoke the refresh token at Keycloak, delete the session, RP-initiated logout.
- Absolute and idle session timeouts configured: 8 h absolute, 30 min idle (decision 7).

**Service clients (foundation)**
- `InternalJwt`: mints an HS256 token per request (issuer `web`, audience per service, lifetime 5 minutes).
- Base client with Faraday:
  - Open and read timeout configurable per service.
  - Retries only for idempotent GETs, with backoff.
  - `traceparent` and request ID are forwarded.
  - No token or key contents in logs.
- Central ProblemDetails mapping to an error hierarchy:

  | Status | Exception | UI behavior |
  |---|---|---|
  | 400 / 422 | `ValidationError` | `errors` as form errors at the field |
  | 401 | `Unauthenticated` | End session, log in again |
  | 403 | `Forbidden` | Locked state |
  | 404 | `NotFound` | Not-found state |
  | 409 | `Conflict` | Conflict with explanation |
  | 5xx, timeout, connection error | `Unavailable` | Error state with retry |

- Return values as immutable value types (`Data.define`), no raw hashes in views.

**First page**
- Read and display the logged-in user's subtree.

**CI**
- Extend `dorny/paths-filter` with a `rails` filter, job in the existing gate.
- Rubocop, Brakeman, Bundler-Audit, tests, Docker build.

**Definition of Done**
- [ ] `docker compose --profile rails up -d` starts, login, subtree visible, logout
- [ ] Request tests for login, callback, logout, expired session, failed refresh
- [ ] Trace in Jaeger shows Rails → Plans as one connected trace
- [ ] CI job green

## Phase 3: Authorization

Before the first mutating feature, because every feature depends on it.

**Rule**
- A pure function `SubtreeContainment.contains?(target:, root:, hierarchy:)`, without HTTP and without side effects.
- Roles identical to `Bff.Auth.Roles`: `RootAdminOnly`, `TenantAdmin`, `ResellerOrAbove`.

**Application**
- Pundit policies per resource (tenant, plan, plan assignment, usage report).
- `after_action :verify_authorized` in all controllers; a forgotten check makes the test fail.
- Hierarchy data comes from Plans via a dedicated resolver; read and mutation paths share the rule, not the data path ([ADR-013](adrs/013-subtree-containment.md)).
- A rejection is a 403, before any request goes to Plans or Usage.

**Tests**
- The rule once, exhaustively: self, direct child, deepest descendant, sibling outside, ancestor outside, foreign tree.
- Per path: reads return no foreign nodes, a mutation on a foreign target yields 403 without a backend call (WebMock verifies that no request went out).
- Parity: every case from `Tests.Bff.Unit/Auth` and the `*AuthorizationTests` in `Tests.Bff.Integration` has a Ruby counterpart; a mapping table in the test folder documents the correspondence.

**Definition of Done**
- [ ] Mapping table complete, all cases green
- [ ] No controller without `verify_authorized`

## Phase 4: Design system

Before the feature pages, so that every page is built in the target style from the start.
Details in the section [UI concept](#ui-concept-pixel-art).

**Definition of Done**
- [ ] Tokens defined in `@theme`, light and dark theme
- [ ] Primitives as ViewComponents with Lookbook previews and component tests
- [ ] Sprites available for all defined UI states
- [ ] AA contrast check passed for all token combinations

## Phase 5: Functional parity

One feature per PR, in this order.
Each row is only done once all UI states from #187 are covered (loading, empty, success, validation error, 401, 403, 404, 409, backend unreachable).

| # | Angular component | BFF endpoint | Rails implementation |
|---|---|---|---|
| 1 | `tenant-nav` | `GET /api/subtree` | Hierarchy map, navigation via Turbo Frame |
| 2 | `tenant-create` | `POST /api/tenants` | Form in a Turbo Frame, node appears via Turbo Stream |
| 3 | `tenant-move` | `PATCH /api/tenants/{id}/parent` | Target selectable only from the own subtree, the server checks anyway |
| 4 | `plans`, `plan-form` | `GET/POST /api/plans`, `PATCH /api/plans/{id}` | Plan list and form |
| 5 | `plan-assign` | `POST /api/tenants/{id}/plan` | Assignment with ceiling check and non-blocking overbooking warning (ADR-002) |
| 6 | `plan-inheritance`, `effective-plans` | `GET /api/effective-plans` | Inheritance chain visible |
| 7 | `check-demo` | `POST /api/check` | Demo key stays server-side, 503 outside Development |
| 8 | `check-history` | (client state) | POST responds with a `turbo_stream` that inserts the entry at the top; no Action Cable |

**Tests per feature**
- Request tests for controllers, including authorization.
- Component tests for the ViewComponents.
- System test for the happy path and at least one error path.
- Client tests against fixtures that are validated against the committed OpenAPI spec.

**Definition of Done**
- [ ] All eight rows green
- [ ] Integration job in CI against the real Compose stack (decision 4): login via Keycloak, create tenant, assign plan, trigger check

## Phase 6: Cutover

**Criteria**
- Parity matrix fully green.
- Authorization mapping fully green.
- Integration job green.

Once all criteria are met, Angular and the BFF are removed immediately, without parallel operation.

**Removal**
- Remove Angular (`src/Web/Admin`), the BFF (`src/Bff`), `Tests.Bff.*` and the Compose profile `v2`.
- Remove issuer `bff` and its key from Plans.
- Remove Keycloak client `metricgate-admin`.
- Remove CI filters and jobs for the BFF and Angular.
- Update README, scope documents and runbook; mark ADR-011 as superseded.

**Rollback**
- The removal happens in its own PR.
- Rollback is a `git revert` of that PR.

## Phase 7: Usage statistics (new scope)

Only after the cutover, because this is not parity but a new feature.

- Usage report per tenant with subtree scope and pagination via `/internal/reports/usage/{tenantId}`.
- Pundit policy: only tenants in the own subtree.
- Charts rendered server-side as SVG in pixel style, no JS chart library.
- Tests as in Phase 5, including authorization.

---

## UI concept: Pixel art

### Guiding idea

MetricGate is a gate, and the gate has a guardian.
The interface plays with arcade and pixel-RPG motifs but remains an admin tool: data and actions are always clearly readable, the fun lives in states, transitions and metaphors.

### Metaphors per area

| Area | Representation |
|---|---|
| Rate-limit demo | Arcade machine: each check is an inserted coin; the token bucket is a pixel bucket that drains and refills; on deny the gate closes with "BLOCKED" |
| Quota | Segmented HP/XP bar, color change at 80 % and 100 % |
| Hierarchy | Pixel map or tree: root as castle, reseller as shop, customer as house; subtree of the selected node highlighted, the user's other own nodes greyed out (decision 11) |
| Plans | Item cards with limits as stat values; inheritance as a chain |
| Usage charts | Stepped bars, rendered server-side as SVG |

### UI states as sprites

| State | Sprite |
|---|---|
| Loading | Running guardian (sprite animation) |
| Empty | Sleeping guardian |
| Success | Gate opens, short spark effect |
| Validation error | Field blinks red, hint speech bubble |
| 401 | Key |
| 403 | Locked door |
| 404 | Empty map |
| 409 | Two figures at the same gate |
| Backend unreachable | Cut cable, retry button |

### Design tokens

- Own, limited palette of 12 to 16 colors, as `@theme` tokens.
- Semantic tokens (`--color-allow`, `--color-deny`, `--color-warn`, `--color-surface`, …) instead of raw colors in components.
- 4 px grid for spacing and sizes.
- `border-radius: 0` everywhere; pixel borders via stepped `box-shadow`s.
- Dark "CRT" theme as default, light theme of equal standing.
- Scanline overlay subtle and switchable.
- Theme and scanline toggles in the header, stored in a plain cookie that the server reads when rendering (decision 9).

### Typography

- Pixel font only for headlines, labels and buttons from 16 px: Pixelify Sans (decision 10).
- Body text, tables and numbers in a highly readable monospace: IBM Plex Mono, tabular figures (decision 10).
- All fonts self-hosted via Propshaft, no external CDN.

### Components

ViewComponents as primitives, each with a Lookbook preview and a component test:
`PixelPanel`, `PixelButton`, `PixelInput`, `Meter`, `Sprite`, `StatusBadge`, `StateView` (renders the matching state from the table above), `Dialog`, `Toast`.

### Assets

- Sprites drawn by hand (Aseprite or Piskel), base size 16×16 or 32×32.
- Scaled by integer factors only, `image-rendering: pixelated`.
- Simple icons alternatively as SVG with `shape-rendering: crispEdges`.
- No assets, characters or palettes from existing games.

### Motion and sound

- Animations via CSS `steps()` and sprite sheets, short (under 400 ms for transitions).
- `prefers-reduced-motion`: animations off, states remain statically visible.
- Sound effects (check allowed, check denied, success), off by default, mute toggle in the header; the setting lives in the same cookie as theme and scanlines (decisions 8 and 9).

### Accessibility

- WCAG AA contrast for all token combinations.
- Allow/deny and status never by color alone, always with icon and text.
- Focus rings as a distinct pixel outline, full keyboard operation.
- Sprites with `alt` text, or `aria-hidden` when purely decorative.
- Turbo Stream updates in `aria-live` regions.

### Frontend security

- Content Security Policy with nonces for Importmap and inline scripts.
- No tokens, keys or secrets in the HTML or in Stimulus values.

---

## Implementation

The plan has been converted into GitHub issues, one milestone per phase:

| Phase | Milestone | Issues |
|---|---|---|
| 0 | [M12: Rails Decision & Contracts](https://github.com/goldbarth/MetricGate/milestone/12) | #239 to #241 |
| 1 | [M13: Backend Preparation for Rails](https://github.com/goldbarth/MetricGate/milestone/13) | #242 to #244 |
| 2 | [M14: Rails Walking Skeleton](https://github.com/goldbarth/MetricGate/milestone/14) | #245 to #255 |
| 3 | [M15: Rails Authorization](https://github.com/goldbarth/MetricGate/milestone/15) | #256 to #258 |
| 4 | [M16: Pixel-Art Design System](https://github.com/goldbarth/MetricGate/milestone/16) | #259 to #264 |
| 5 | [M17: Functional Parity](https://github.com/goldbarth/MetricGate/milestone/17) | #265 to #273 |
| 6 | [M18: Cutover](https://github.com/goldbarth/MetricGate/milestone/18) | #274 |
| 7 | [M19: Usage Statistics](https://github.com/goldbarth/MetricGate/milestone/19) | #275 to #276 |

All issues carry the label [`rails`](https://github.com/goldbarth/MetricGate/labels/rails).
The issues are written in English and refer to this English version of the plan.

---

## Risks

| Risk | Mitigation |
|---|---|
| Authorization bypass in Rails | Pundit with `verify_authorized`, exhaustive rule tests, parity mapping to `Tests.Bff` |
| Refresh-token race on parallel requests | Lock per session during refresh |
| Contract drift between Rails and .NET | Committed specs, drift check, fixture validation |
| Pixel style at the expense of readability | Pixel font only for headlines, mono for data, contrast check |
