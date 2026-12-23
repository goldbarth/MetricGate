# MetricGate Web (Rails)

Rails frontend that replaces the Angular client and the BFF ([ADR-014](../../../docs/adrs/014-rails-frontend.md)).
Scope and stack: [implementation plan](../../../docs/plan-rails-frontend-en.md).
The app has no database: no Active Record, no Solid Queue, Solid Cache or Solid Cable.
It uses no Rails credentials: production reads `SECRET_KEY_BASE` from the environment.

## Requirements

- Ruby as pinned in `.ruby-version`; Rails as pinned in `Gemfile`.
- Chromium or Chrome for system tests (Cuprite).

With mise: `mise trust && mise install` in this directory. `mise.toml` makes mise read `.ruby-version`.

## Development

```sh
bin/setup          # install gems, then start bin/dev
bin/dev            # Puma on port 3000 plus the Tailwind watcher
```

`GET /up` is the health check.

## Sessions

Sessions live server-side in Redis (`RedisSessionStore`, `config/initializers/session_store.rb`).
The `_metricgate_session` cookie holds only the session ID and is `Secure`, `HttpOnly` and `SameSite=Lax`.
`SessionTimeouts` deletes expired sessions and redirects to `/login`.
If Redis is unreachable, requests that need a session get the Unavailable page (HTTP 503).

| Variable | Default | Purpose |
|---|---|---|
| `REDIS_URL` | `redis://localhost:6379` | Redis instance shared with Enforcement |
| `SESSION_REDIS_DB` | `1` | Session DB index; `0` is rejected at boot because Enforcement uses it |
| `SESSION_KEY_PREFIX` | `metricgate-web:session:` | Prefix for session keys |
| `SESSION_IDLE_TIMEOUT_MINUTES` | `30` | Idle timeout; also the Redis TTL |
| `SESSION_ABSOLUTE_TIMEOUT_HOURS` | `8` | Maximum session age since login |

## Service clients

Clients for Plans, Usage and Enforcement subclass `ServiceClient` (`lib/service_client.rb`), a Faraday connection that:

- applies the open and read timeout of its service;
- retries only GET requests after a timeout or connection error, with exponential backoff; POST, PATCH, PUT and DELETE are sent once;
- forwards the W3C `traceparent` of the current trace and the Rails request ID (`X-Request-Id`);
- logs one JSON line per attempt with `Authorization` and `X-Api-Key` replaced by `[FILTERED]`, and no bodies;
- maps every response outside 2xx, timeout and connection error to a `ServiceClient::Error` subclass (`ProblemDetailsMapping`);
- with `as: SomeType`, returns the JSON body as `Data.define` instances (or a frozen array of them), so views never receive raw hashes.

| Response | Error | UI behavior (`ApplicationController`) |
|---|---|---|
| 400 / 422 | `ValidationError` | `#errors` (ProblemDetails `errors`, keyed by snake_case field name, e.g. `:tenant_id`) shown at the field, ProblemDetails `detail` when `errors` is empty; without a form, a 422 page shows them |
| 401 | `Unauthenticated` | session deleted, redirect to `/login` |
| 403 | `Forbidden` | locked state, HTTP 403 |
| 404 | `NotFound` | not-found state, HTTP 404 |
| 409 | `Conflict` | conflict state with ProblemDetails `detail`, HTTP 409 |
| 429, 5xx, timeout, connection error, 2xx body that is not JSON | `Unavailable` | error state with retry link, HTTP 503 |
| any other status, 2xx JSON that does not match the value type (e.g. a missing member) | `ServiceClient::Error` (base) | unexpected state without retry, HTTP 500 |

Mapping uses the status code, so a body that is not ProblemDetails still maps.
`ApplicationController` declares the catch-all for the base class before the subclass handlers,
because Rails checks `rescue_from` handlers from the last declared to the first.
The views in `app/views/errors/` render the states with `StateViewComponent` (see [Components](#components)).

`InternalJwt` (`lib/internal_jwt.rb`) mints a new HS256 token per request for Plans and Usage: issuer `web`, audience `plans` or `usage`, lifetime 5 minutes.
Enforcement `/check` uses the demo API key in `X-Api-Key` instead.
The app does not boot without `INTERNAL_JWT_SECRET`; only the asset build (`SECRET_KEY_BASE_DUMMY`) skips the check.

| Variable | Default | Purpose |
|---|---|---|
| `INTERNAL_JWT_SECRET` | none, required | `web` issuer key, `Internal:Keys:web` in Plans and Usage |
| `<SERVICE>_API_URL` | none | Base URL; `SERVICE` is `PLANS`, `USAGE` or `ENFORCEMENT` |
| `<SERVICE>_OPEN_TIMEOUT_SECONDS` | `2` | Connect timeout |
| `<SERVICE>_READ_TIMEOUT_SECONDS` | `5` | Read timeout |
| `<SERVICE>_GET_RETRIES` | `2` | GET retries after a timeout or connection error |
| `<SERVICE>_RETRY_BACKOFF_SECONDS` | `0.1` | Wait before the first retry, doubled per retry |

`PlansClient` (`app/clients/plans_client.rb`) wraps Plans:

| Method | Plans endpoint | Returns |
|---|---|---|
| `subtree(tenant_id)` | `GET /internal/tenants/{id}/subtree` | frozen array of `PlansClient::TenantNode` (`id`, `name`, `type`, `parent_id`) |

Test fixtures for Plans responses (`test/fixtures/files/plans/`) are validated against `contracts/openapi/plans.json` with `json_schemer`.

For local development outside Compose, use the `web` key from the [Plans development settings](../../Plans/Plans.Api/appsettings.Development.json):
`INTERNAL_JWT_SECRET=dev-internal-web-key-change-in-production bin/dev`.

## Login

Users log in via OIDC against the Keycloak client `metricgate-web` (`config/initializers/omniauth.rb`):
Authorization Code flow with PKCE (`S256`), `state` and `nonce`.
`/login` posts to `/auth/openid_connect` with a CSRF token; GET on that path does not start the flow.
The callback exchanges the code server-side, verifies the ID and access tokens against the realm JWKS,
rotates the session ID and stores the user (subject, MetricGate realm roles, `tenant_id`) and the tokens in the Redis session.
Callback errors render a login error page with a retry link.
Every controller requires a logged-in user unless it skips `require_login`; unauthenticated requests are redirected to `/login`.

**Log out** sends `DELETE /logout` with a CSRF token; GET on that path is not routed.
Rails revokes the refresh token at the Keycloak revocation endpoint, deletes the session in Redis, expires the session cookie
and redirects to the Keycloak end-session endpoint with `id_token_hint` and `post_logout_redirect_uri` (RP-initiated logout).
Both endpoints come from OIDC discovery.
If the revocation fails, the session is still deleted and the redirect still happens; the log records only the HTTP status or error class.
If discovery is unavailable, the browser goes straight to the post-logout URI.

The browser and the container must reach Keycloak under the same issuer: add `127.0.0.1 keycloak` to `/etc/hosts` (see the repository README).

| Variable | Default | Purpose |
|---|---|---|
| `OIDC_ISSUER` | `http://keycloak:8080/realms/metricgate` | Realm issuer, used for discovery |
| `OIDC_CLIENT_ID` | `metricgate-web` | Keycloak client |
| `OIDC_CLIENT_SECRET` | none | Client secret; without it Keycloak rejects the code exchange |
| `OIDC_REDIRECT_URI` | `https://localhost:7004/auth/openid_connect/callback` | Registered redirect URI |
| `OIDC_POST_LOGOUT_REDIRECT_URI` | `https://localhost:7004/` | Registered post-logout redirect URI |

### Token refresh

Every authenticated request checks the access token in the session first (`TokenRefresh`, called from `Authentication`).
If it has expired or expires within the margin, Rails refreshes it at the Keycloak token endpoint and stores the rotated tokens in the session.
Outgoing calls that need the user's access token use `current_access_token`, which refreshes the same way.

Keycloak rotates refresh tokens, so the refresh runs under a lock per session (`SessionLock`) on the session Redis.
The lock holds across all Puma processes and threads.
A request that waited on the lock reads the tokens again and uses the ones the refreshing request stored.
A request that did not change the tokens itself writes its session with the tokens currently stored in Redis
(`RedisSessionStore`, WATCH/MULTI), so a request that started before a parallel refresh does not restore the old tokens when it finishes.
A session that a parallel logout or rejected refresh deleted is not written back by a request that loaded it earlier.

- Keycloak rejects the refresh (`invalid_grant`, revoked token, any 4xx): the session is deleted and the request is redirected to `/login`.
  Loaded into a Turbo frame, the login page asks Turbo for a full-page reload.
- Keycloak unreachable, timed out or 5xx, or the lock not acquired in time: the Unavailable page (HTTP 503); the session is kept.

| Variable | Default | Purpose |
|---|---|---|
| `TOKEN_REFRESH_MARGIN_SECONDS` | `30` | Refresh when the access token expires within this margin; keep it below the Keycloak access token lifespan |
| `TOKEN_REFRESH_TIMEOUT_SECONDS` | `2` | Open and read timeout of the token request; the lock TTL is twice this plus 3 s |
| `TOKEN_REFRESH_LOCK_WAIT_SECONDS` | `5` | How long a request waits for the refresh lock before it renders the Unavailable page |

## Content Security Policy

Every HTML response carries an enforced `Content-Security-Policy` header (`config/initializers/content_security_policy.rb`):

| Directive | Sources |
|---|---|
| `default-src`, `img-src`, `font-src`, `connect-src`, `base-uri` | `'self'` |
| `script-src`, `style-src` | `'self'` and a per-request nonce; no `'unsafe-inline'` or `'unsafe-eval'` |
| `object-src`, `frame-ancestors` | `'none'` |
| `form-action` | `'self'` and the origin of `OIDC_ISSUER`, since login and logout redirect to Keycloak |

The nonce is random per request.
`javascript_importmap_tags` and `javascript_tag` add it to their tags, and Turbo reads it from the `csp-nonce` meta tag.
Inline style attributes are blocked; put styles in the stylesheet.
After a Turbo Drive visit, the browser still enforces the nonce of the last full page load.
An inline `<script>` in a page reached by a Drive visit is therefore blocked, so put JavaScript in importmap modules or Stimulus controllers.

Tokens, the client secret, the internal JWT key and other secrets stay on the server.
They never appear in HTML, data attributes or Stimulus values.
`SecretLeakAssertions` (`test/support/secret_leak_assertions.rb`) does a string search for them in rendered HTML.
Add any new secret to `configured_secrets`.

## Root page

After login, `/` lists the subtree of the session's `tenant_id` (name, type, parent), read from Plans with an Internal JWT.
Like the BFF's `GET /api/subtree`, a session without a valid `tenant_id` (in the realm seed, `root-admin`) gets the forbidden state (HTTP 403) and Plans is not called.
The page renders only nodes that `SubtreeContainment` places within the caller's subtree, even if Plans returns more.
An empty subtree renders the empty state; Plans errors render their state as listed under [Service clients](#service-clients).
The Rails request and the Plans call share one trace: the Faraday span is a child of the Rails server span and `traceparent` goes to Plans.

## Authorization

Rails is the only place that checks whether a user may perform an action; Plans and Usage see only the `web` service identity (ADR-012, ADR-014).
Every controller action calls `authorize` with a Pundit policy (`app/policies`); `ApplicationController` runs `after_action :verify_authorized`,
so an action without `authorize` raises `Pundit::AuthorizationNotPerformedError`.
Only the unauthenticated endpoints in `SessionsController` (login page, OIDC callback and failure, logout) skip it;
`test/controllers/authorization_coverage_test.rb` holds the skip list and fails for any other routed action without the check.
In the test environment only, it also lists ViewComponent's `/_system_test_entrypoint`, which the gem routes in test and no config turns off.
The Hotwire Native history routes of turbo-rails are turned off (`config.turbo.draw_routes = false`), since there is no native app.

A denied action renders the forbidden state (HTTP 403) before anything is sent to Plans or Usage.
The policies apply the BFF role gates (`Roles`) and `SubtreeContainment`; `root-admin` bypasses containment,
and a session without a valid `tenant_id` and without `root-admin` is denied every subtree-scoped action.

| Policy | Query | Role gate | Containment |
|---|---|---|---|
| `TenantPolicy` | `show?` (subtree read) | none | tenant in subtree |
| `TenantPolicy` | `create?` | `RESELLER_OR_ABOVE` | parent in subtree |
| `TenantPolicy` | `move?` | `RESELLER_OR_ABOVE` | tenant and new parent in subtree |
| `PlanPolicy` | `index?` | `TENANT_ADMIN` | owner in subtree |
| `PlanPolicy` | `create?`, `update?` | `ROOT_ADMIN_ONLY` | none |
| `PlanAssignmentPolicy` | `create?` | `RESELLER_OR_ABOVE` | tenant in subtree |
| `UsageReportPolicy` | `show?` | `TENANT_ADMIN` | tenant in subtree |

The role gate runs first, so a role failure sends no request.
The caller's hierarchy comes from `SubtreeResolver` (`GET /internal/tenants/{tenant_id}/subtree`), at most once per request,
and is separate from the fetch a page uses to render its data (ADR-013: the rule is shared, the data path is not).

## Design tokens and display preferences

The pixel-art design tokens live in `app/assets/tailwind/theme.css`, the only file allowed to contain raw colors:

- Palette: 15 base colors as `--palette-*`. They generate no utilities.
- Semantic tokens: `--color-surface`, `--color-surface-raised`, `--color-text`, `--color-text-muted`, `--color-link`,
  `--color-border`, `--color-focus`, `--color-allow`, `--color-deny`, `--color-warn` and `--color-scanline`.
  Use them through their utilities (`bg-surface`, `text-text`, `text-allow`, ...). Tailwind's default colors are removed.
- The dark "CRT" theme is the default; `html.theme-light` redefines every semantic token.
- `--spacing` and `--pixel` are 4 px, radii are removed and `border-radius: 0` applies to every element.
  `pixel-border` draws a stepped pixel border with box-shadows.
- `html.scanlines` lays a subtle stripe overlay over the page.

The header toggles (`preferences_controller.js`) switch the theme, scanlines and sound (see
[Sound effects](#sound-effects)) and store them in the plain cookie `metricgate_prefs` (for example `theme=light&scanlines=off&sound=off`; `SameSite=Lax`,
`Secure`, one year, not the session cookie).
The layout reads it through `UiPreferences` and renders the classes on `<html>` in the first response, so the page
never shows the wrong theme. Without the cookie, or with unknown values: dark theme, scanlines on, sound off.

`test/design/design_tokens_test.rb` checks WCAG AA contrast (4.5:1 for text, 3:1 for borders and focus rings) for every
foreground/background pair in both themes, also under the scanline overlay. Add new pairs there.
`test/design/no_raw_colors_test.rb` rejects hex and functional colors in views, components, helpers, JavaScript and
stylesheets outside the token file.

### Typography

Two self-hosted fonts, exposed as `@theme` tokens in `theme.css` (Tailwind's default families are removed):

| Token | Font | Used for |
|---|---|---|
| `--font-display` | Pixelify Sans | Headlines (`h1`–`h6`), labels and buttons only, never below `--display-min-size` (16 px) |
| `--font-body` | IBM Plex Mono | Body text, tables and numbers, with `font-variant-numeric: tabular-nums` |

A single base rule in `application.css` assigns the pixel font; everything else inherits Plex Mono from `body`.
Do not use the `font-display` utility on other elements or `text-*` sizes below 16 px on headlines, labels or buttons.

The WOFF2 files and their OFL license files live in `app/assets/fonts/<font>/` and are served by Propshaft from the
app origin; the `@font-face` rules use root-relative URLs, which Propshaft rewrites to digested paths.
No page loads anything from a CDN or font service.

| File | Source |
|---|---|
| `pixelify-sans/PixelifySans.woff2` | Variable font (`wght` 400–700) `PixelifySans[wght].ttf` from [google/fonts](https://github.com/google/fonts/tree/main/ofl/pixelifysans), converted with `woff2_compress` |
| `pixelify-sans/OFL.txt` | `OFL.txt` from the same directory |
| `ibm-plex-mono/IBMPlexMono-Regular.woff2`, `IBMPlexMono-Bold.woff2` | `fonts/complete/woff2/` of the [IBM Plex Mono release](https://github.com/IBM/plex/releases) |
| `ibm-plex-mono/OFL.txt` | `LICENSE.txt` of the same release |

`test/design/typography_test.rb` checks the tokens, that only the headline, label and button rule assigns the pixel
font, the font files and licenses, and that stylesheets reference no other host.
`test/system/typography_test.rb` records every browser request of a page load with Ferrum and fails on any request to
another host; it also checks the rendered font families, sizes and `tabular-nums`.

### UI state sprites

Each UI state has its own pixel-art sprite sheet in `app/assets/images/sprites`: a PNG with the frames side by side,
and next to it a `.piskel` source file with the same frames.

| State | File | Frames | Sprite |
|---|---|---|---|
| Loading | `loading` | 4 × 16×16, loop | Running guardian |
| Empty | `empty` | 2 × 16×16, loop | Sleeping guardian |
| Success | `success` | 4 × 16×16, once, 320 ms | Gate opens with a spark; rests open |
| Validation error | `validation_error` | 2 × 16×16, 3 × 120 ms | Field blinks red under a hint speech bubble; rests red |
| 401 | `unauthenticated` | 1 × 16×16 | Key |
| 403 | `forbidden` | 1 × 16×16 | Locked door |
| 404 | `not_found` | 1 × 16×16 | Empty map |
| 409 | `conflict` | 1 × 32×32 | Two figures at the same gate |
| Backend unreachable | `unavailable` | 2 × 16×16, loop | Cut cable, sparking |

The sprites are drawn as pixel grids in `lib/sprites/catalog.rb`: one character per pixel, each naming a palette color
from `theme.css`. `bin/rails sprites:generate` renders them with Ruby's standard library only (`lib/sprites`), so the
sheets always use the palette. After changing a grid, run the task and commit the PNG and `.piskel` files.
To refine a sprite in Piskel, open its `.piskel` file, then copy the result back into its grid; the generator stays the
source of truth.

`app/assets/tailwind/sprites.css` displays them: `sprite sprite-<state>` (for example `sprite sprite-not-found`),
with `sprite-scale-1` to `sprite-scale-4` (default 2). Every size is the base size times that integer factor,
and `image-rendering: pixelated` keeps the pixels square. Animations step through the frames with `steps()`;
one-shot animations end within 400 ms, and `prefers-reduced-motion` turns them off and shows the resting frame.
The retry button of the unreachable state is not part of the image: `StateViewComponent` renders it as a real link.

`test/design/sprites_test.rb` checks that the committed sheets and sources match the generator, that every opaque pixel
is a palette color, the frame sizes from the PNG headers, the integer scale factors, `image-rendering: pixelated`,
the `steps()` counts and the animation durations.

### Components

The UI primitives are ViewComponents in `app/components`, styled in `app/assets/tailwind/components.css`.
Each has previews in `test/components/previews` and a component test in `test/components`.

| Component | Purpose |
|---|---|
| `PixelPanelComponent` | Box with the pixel border; with `title:` a region labelled by its heading |
| `PixelButtonComponent` | `<button>` (variants `primary`, `secondary`, `danger`), or with `href:` a link that looks like a button |
| `PixelInputComponent` | Labelled field; `errors:` takes `ServiceClient::ValidationError#errors` and shows the messages for `field:` |
| `MeterComponent` | Segmented bar; `segments:` and `thresholds:` (`warn`, `deny` as fill ratios, default 0.8 and 1.0) |
| `SpriteComponent` | UI state sprite; needs `alt:` (rendered as `role="img"`) or `decorative: true` (`aria-hidden`), otherwise `ArgumentError` |
| `StatusBadgeComponent` | Status as pixel icon and text (`allow`, `deny`, `warn`, `info`), never color alone |
| `StateViewComponent` | Sprite, heading and text of a UI state; the unreachable state takes `retry_url:` |
| `DialogComponent` | Trigger button and native modal `<dialog>`; focus stays inside, Escape closes it and the focus returns to the trigger |
| `ToastComponent` | Toasts in the `aria-live` region `#toasts`, rendered empty in the layout as a Turbo Stream target |

`StateViewComponent` covers loading, empty, success, validation error, 401, 403, 404, 409 and backend unreachable,
plus `unexpected` (a response outside the mapping table: cut cable sprite, no retry).
The views in `app/views/errors` render the states through it.

Every interactive element shows the pixel focus outline of `:focus-visible`.
Under `prefers-reduced-motion: reduce` a base rule in `application.css` turns off every animation and transition;
sprites show their resting frame and an invalid field rests red.

`bin/dev` serves the previews in Lookbook at `/lookbook`; the gem is in the development group.
In the test environment ViewComponent serves them under `/rails/view_components`. The system tests
`test/system/component_keyboard_test.rb` and `test/system/reduced_motion_test.rb` use these pages.

### Sound effects

Three short chiptune effects live in `app/assets/sounds` and are served by Propshaft: `allow.wav` (check allowed),
`deny.wav` (check denied) and `success.wav` (success state). They are original: `lib/sounds/generator.rb` synthesizes
them as quiet 8-bit square-wave notes with Ruby's standard library. After changing the notes, run
`bin/rails sounds:generate` and commit the WAV files. `app/assets/sounds/LICENSE.txt` records their license (MIT, as
the repository).

Sound is off by default. The **Sound** toggle in the header (`preferences_controller.js`) sets `data-sound` on `<html>`
and stores `sound=on|off` in the preference cookie; the server renders the toggle state from the cookie on the first
response. The toggle's accessible name stays "Sound" and `aria-pressed` announces the state; a pixel speaker icon and
the text "on" or "off" show it visually.

`sound_controller.js` on `<body>` plays an effect on a bubbling `sound:play` event with `detail: { name }` (`allow`,
`deny` or `success`) and does nothing while muted, so no audio is loaded or played before the user unmutes.
`StateViewComponent` cues `success` through `sound_cue_controller.js` when a success state appears, also when it is
appended by a Turbo Stream. The check demo (#271) dispatches `allow` and `deny`, for example:

```js
element.dispatchEvent(new CustomEvent("sound:play", { bubbles: true, detail: { name: "allow" } }))
```

`test/design/sounds_test.rb` checks that the files match the generator, their format and duration (at most 400 ms), and
the license. `test/system/sound_effects_test.rb` stubs `HTMLMediaElement.prototype.play` and checks muted and unmuted
playback, persistence across reload and keyboard operation of the toggle.

## Checks

```sh
bin/rails test
bin/rails test:system
bin/rubocop
bin/brakeman --no-pager
bin/bundler-audit
bin/ci             # all of the above plus the importmap audit
```

CI runs the same checks (Bundler-Audit with `--update`) plus a `docker build` in the `rails` job of `.github/workflows/ci.yml`.
The job runs when `src/Web/Rails/**` changes and is gated by `ci-gate`.

The CSP system test (`test/system/content_security_policy_test.rb`) logs in and out in headless Chrome.
Ferrum intercepts the browser's requests to Keycloak and redirects them as Keycloak would.
The test fails on any console message about a CSP violation.

The request tests use an in-memory Redis fake.
The checks against a real Redis (session store, and the threaded token refresh lock test) are opt-in locally,
for example against the compose `redis` service; CI runs them against a Redis service container:

```sh
RAILS_LIVE_REDIS=1 REDIS_URL=redis://localhost:$REDIS_PORT bin/rails test test/integration/redis_session_store_live_test.rb test/integration/token_refresh_concurrency_test.rb
```
