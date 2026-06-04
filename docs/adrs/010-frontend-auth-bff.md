# ADR-010: Frontend Authentication — BFF Pattern vs SPA-with-Token

**Date:** 2026-06-03 **Status:** Accepted

---

## Context

MetricGate V2 adds an admin frontend for tenant admins: subtree navigation, plan definition and assignment, and a check-path demo widget. The frontend is the first browser-based client in the system. Until now every caller authenticated through a non-browser channel — external API consumers via API key, tenant admins via OIDC bearer tokens against the Plans/Usage APIs, services via Internal JWT ([ADR-009](009-service-to-service-auth.md)).

A browser client changes the threat model. The admin panel carries **real reseller rights**: a reseller admin manages foreign sub-tenants, assigns plans, and (in V2.2) rotates API keys. Whatever credential the browser holds is exactly what an attacker gains by compromising the browser. The central question is therefore not *how the user logs in* — that is OIDC against Keycloak, unchanged from V1 — but *where the resulting tokens live* and *what the browser is allowed to hold*.

Two architectures were considered for this:

1. **SPA-with-token** — the single-page app performs the OIDC flow itself (authorization code with PKCE), receives access and refresh tokens, and stores them in the browser. The SPA calls Plans, Usage, and Enforcement directly, attaching the access token as a bearer header.
2. **Backend-for-Frontend (BFF)** — a server-side component performs the OIDC flow, holds the tokens server-side, and issues the browser only an httpOnly session cookie. The browser talks exclusively to the BFF; the BFF forwards to the backend services.

The deployment context that shapes the choice: a small team, services under Docker Compose, no service mesh, an existing Internal-JWT pattern for service-to-service calls ([ADR-009](009-service-to-service-auth.md)), and the V1 scope's explicit note that "cookie auth integration" was a required feature deferred to V2.

---

## Decision

We authenticate the frontend with the **BFF pattern**: a dedicated ASP.NET Core process holds the OIDC tokens server-side and issues the browser an httpOnly, Secure, SameSite session cookie. The browser never receives token material. We implement it with **Duende.BFF**.

### Option A — SPA-with-token (rejected)

|               |                                                                                                                                                                                                                                                                                                                                       |
| ------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Strengths** | No additional server-side component. The SPA owns the full flow; deployment is a static bundle behind any host. PKCE is the modern, well-documented browser flow. Direct service calls mean no proxy hop and no aggregation layer to maintain.                                                                                          |
| **Costs**     | Tokens live in the browser. Whether in memory, `localStorage`, or `sessionStorage`, an access or refresh token reachable by JavaScript is exfiltrable by any XSS that lands — and XSS is the dominant frontend vulnerability class. For a panel carrying reseller rights, this is the wrong credential exposure. Refresh-token storage in the browser is worse: a long-lived credential in the most-attacked surface. CORS must be opened on every service the SPA calls directly. |
| **Verdict**   | The convenience does not justify putting reseller-scoped credentials in the browser. XSS token exfiltration is an attack class we can remove entirely rather than mitigate.                                                                                                                                                              |

### Option B — BFF (chosen)

|               |                                                                                                                                                                                                                                                                                                          |
| ------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Strengths** | Tokens never reach the browser — XSS token exfiltration is eliminated as a class, not mitigated. The browser holds only an httpOnly cookie, unreadable by JavaScript. The BFF doubles as the aggregation layer in front of the three services, so the frontend has one origin and one contract to talk to. Service calls reuse the Internal-JWT pattern from [ADR-009](009-service-to-service-auth.md). Closes the cookie-auth requirement deferred from V1. |
| **Costs**     | An additional server-side component to build, deploy, and operate. Cookie-based auth reintroduces CSRF, which bearer-token auth did not have to consider — this must be handled explicitly. The BFF becomes a second synchronous caller of Plans, expanding the synchronous surface ([ADR-006](006-service-communication.md)).               |
| **Verdict**   | The added component is justified: it removes an entire attack class, consolidates frontend access, and reuses existing service-auth machinery. CSRF is a known, bounded problem with a standard solution.                                                                                                |

### Sub-decision — Duende.BFF vs hand-rolled OIDC

The BFF can be built on **Duende.BFF** (a maintained library purpose-built for this pattern) or **hand-rolled** on ASP.NET Core's native OIDC and cookie middleware. This mirrors the build-vs-adopt tension already faced in [ADR-005](005-mediator-abstraction.md), where the in-house mediator won because the pattern was trivial (~30 LOC) and full control outweighed a dependency.

The BFF is the opposite case. Session management, silent token refresh, RP-initiated logout, antiforgery integration, and secure cookie handling are **not** trivial, and getting any of them subtly wrong is a security defect rather than a stylistic one. The pattern's surface is large enough that a maintained, security-reviewed library is the lower-risk choice — the reasoning that favored the in-house mediator points the other way here.

**License.** Duende's licensing has a free tier for development and personal/non-commercial use, with no time limit. MetricGate is a public, non-commercial portfolio repository and falls within that tier. The license therefore poses no obstacle for this project's context.

**Chosen:** Duende.BFF. **Rejected:** hand-rolled OIDC — viable and dependency-free, but it reimplements security-sensitive plumbing that a maintained library already gets right, with no compensating benefit at this scale.

### Implementation of the chosen path

**Topology.** Same-origin. The BFF serves the Angular bundle as static assets with SPA-fallback routing, and exposes the API/proxy routes on the same origin. One origin removes CORS from the frontend entirely and gives the session cookie a single, unambiguous scope.

**Session.** The OIDC authorization-code-with-PKCE flow runs server-side in the BFF against Keycloak. On success the BFF establishes a server-side session and sets an httpOnly, Secure, SameSite cookie. Access and refresh tokens are held server-side only; silent refresh happens in the BFF, transparent to the browser. Logout invalidates the server session, clears the cookie, and optionally performs RP-initiated logout against Keycloak.

**CSRF.** We use Duende.BFF's built-in CSRF defense — a static custom request header (`X-CSRF: 1`) required on all state-changing requests — rather than a separate ASP.NET antiforgery token. The mechanism rests on the fact that a cross-origin attacker cannot set a custom request header without a CORS grant, so the header's presence alone proves a same-origin caller. Angular attaches it via an `HttpInterceptor` on mutating requests; the BFF rejects state-changing requests that lack it. Read-only requests are exempt.

This is the coherent choice given the decision to adopt Duende.BFF: the same layer that holds the session and runs the OIDC flow also answers the CSRF problem that cookie auth reintroduces. Standing up ASP.NET antiforgery alongside Duende would mean two mechanisms for one concern. The trade-off is a small, explicit Angular interceptor instead of Angular's automatic `XSRF-TOKEN`-cookie handling. If a future iteration introduces state-changing endpoints **outside** Duende's proxy/forward path, this single-mechanism assumption is the point to revisit.

**Service calls.** When the BFF calls Plans (and later Usage), it uses the Internal-JWT pattern from [ADR-009](009-service-to-service-auth.md) with its own issuer (`bff`) and the appropriate audience. The session cookie authenticates browser → BFF; the Internal JWT authenticates BFF → service. The two trust domains stay separate, as they do for the Enforcement → Plans edge.

### Login flow as realized (#164)

The authorization-code-with-PKCE flow is wired with ASP.NET Core's OIDC handler against the existing confidential Keycloak client `metricgate-admin`; the cookie scheme is the default, OIDC the default challenge and sign-out scheme. Three concrete decisions go beyond the high-level "Session" sketch above — two that sharpen the *tokens-server-side-only* guarantee, and one forced by an external constraint.

- **Server-side sessions, not token-in-cookie.** Duende's server-side session store (`AddServerSideSessions`) keeps the access and refresh tokens in a server-side store; the browser cookie carries only an opaque session key. This makes *no token material reaches the browser* literally true rather than a claim resting on cookie encryption — even the encrypted-cookie (`SaveTokens` only) form places token bytes in the browser. The store is in-memory in development; a persistent store (EF/Redis) is required in production so sessions survive restarts and span instances.

- **Session cookie hardening implies HTTPS in development.** The cookie is `httpOnly`, `Secure`, `SameSite=Strict`. `Secure` plus the OIDC handler's `SameSite=None` correlation/nonce cookies (which must survive the cross-site round trip to Keycloak) require the BFF to run over HTTPS — so local development runs over HTTPS too, not only production.

- **Pushed Authorization Requests force exact redirect URIs.** .NET 10's OIDC handler defaults to `PushedAuthorizationBehavior.UseIfAvailable`, and Keycloak 26 advertises PAR, so the authorization request is pushed on the back channel and only a `request_uri` travels through the browser. Keycloak validates `redirect_uri` at the PAR endpoint and **rejects wildcard redirect URIs there** — including the `http://localhost:*/*` wildcard inherited from the V1 realm seed. The seed therefore registers the BFF's **exact** callbacks (`/signin-oidc`, `/signout-callback-oidc`). The alternative — disabling PAR (`PushedAuthorizationBehavior.Disable`) to keep wildcard redirects — was rejected: PAR is the more secure default (no authorization parameters or redirect target exposed in the browser URL) and exact redirect URIs remove the wildcard open-redirect surface. The cost is that the realm seed is now coupled to the BFF's host and port; any new BFF origin must register its own exact callbacks.

### Logout flow as realized (#165)

Logout is the Duende.BFF management endpoint `/bff/logout`, auto-mapped by the v4 middleware — no endpoint code of our own. The login wiring (#164) already carries it; the work here was to make the guarantees explicit and verify them. Four behaviors together ensure a logout actually ends the session everywhere, not just in the browser.

- **Server-side invalidation, not just cookie clearing.** Because the session is server-side, logout deletes the session-store entry. Verified by replay: a session cookie captured before logout returns `401` when reused afterwards — the cookie is still a valid DataProtection blob, but the server no longer recognizes the session. The response additionally clears the cookie (`Set-Cookie` with a 1970 expiry).

- **Refresh-token revocation at Keycloak.** `BffOptions.RevokeRefreshTokenOnLogout` (Duende's default, set explicitly to keep the guarantee visible) sends a request to Keycloak's `revoke` endpoint on sign-out, so the session's long-lived credential cannot be reused after logout. Invalidation reaches the IdP, not only the local store.

- **RP-initiated end-session.** With `DefaultSignOutScheme = oidc`, `/bff/logout` redirects to Keycloak's `end_session_endpoint` with an `id_token_hint` and `post_logout_redirect_uri`, terminating the Keycloak SSO session, then returns via `/signout-callback-oidc`. The post-logout target reuses the client's exact redirect URIs (`post.logout.redirect.uris = +`), so the same exact-URI constraint from the login flow applies.

- **Logout-CSRF guard.** Duende's logout endpoint requires the session id as a `?sid=` query parameter — surfaced to the frontend through the `bff:logout_url` claim on `/bff/user` — so a third-party page cannot force a logout by linking to `/bff/logout`.

### Token refresh as realized (#166)

Silent refresh is provided by Duende's user-token management (`Duende.AccessTokenManagement`, bundled with the BFF) on top of the server-side session from #164. The mechanism and, importantly, its boundary:

- **On-demand, at token use.** The access token is refreshed when it is *consumed* — when the BFF forwards a request to a backend service and asks the session for a user access token. `UserTokenManagementOptions.RefreshBeforeExpiration` (set explicitly to one minute, Duende's default) refreshes the token once it is within that window of expiry, using the refresh token held in the server-side session. The renewed token is written back to the session; the browser is never involved and never sees a token. There is no proactive background refresh — loading the session for a non-forwarding request (e.g. `/bff/user`) does not refresh, which was confirmed empirically.

- **The trigger lives with forwarding (#168).** Because refresh happens at the point a token is used, the only production trigger is the backend forward introduced in #168. The end-to-end "expired token refreshed before forwarding" and "refresh failure → 401" paths are exercised there, and covered by the auth-flow integration tests in #186. What #166 settles is the configuration and the guarantee, not a new trigger.

- **Refresh failure forces re-login.** When the refresh token is rejected — revoked on logout (#165) or the Keycloak SSO session has ended — the token request fails and the forwarded call returns a clean 401 to the frontend, which re-initiates the login flow. No partial or stale token is forwarded.

- **The refresh token never reaches the browser.** It lives only in the server-side session store — verified in #164 (the cookie is an opaque DataProtection blob). This is the property that makes server-side refresh meaningful: a browser-held refresh token would defeat the BFF pattern entirely.

### CSRF protection as realized (#167)

The CSRF sub-decision above (Duende's static custom-header check over ASP.NET antiforgery) was made concrete with no new mechanism — only the contract made explicit and the convention fixed.

- **The anti-forgery contract is explicit in `AddBff` options.** Duende's anti-forgery middleware is auto-registered with `UseBff()`; the header name (`X-CSRF`) and value (`1`) are set explicitly in `Program.cs` — Duende's defaults, pinned so the contract is visible in the security pipeline and stable for the Angular client. `DisableAntiForgeryCheck` is a typed wrapper left at its enabled default.

- **The check applies only to endpoints carrying BFF API metadata.** Duende attaches the anti-forgery requirement to BFF API endpoints (remote `MapRemoteBffApiEndpoint`, local `.AsBffApiEndpoint()`); safe methods (GET/HEAD/OPTIONS) and the management endpoints (`/bff/login`, `/bff/user`) are exempt. The defence is the custom-header requirement plus the `SameSite=Strict` session cookie — a cross-site caller can set neither.

- **The convention is a standing constraint, documented in `src/Bff/CLAUDE.md`.** Every mutating route is registered as a BFF API endpoint so the check is attached automatically; skipping it requires the deliberate, reviewed opt-out `IBffApiSkipAntiForgery`, never the default. The Angular side sends the static `X-CSRF: 1` via a default-header interceptor (it is not a cookie-derived token); that client wiring is deferred to the scaffold (#171).

### Internal-JWT edge as realized (#168)

The BFF → Plans edge auth was built **on its own**, deliberately without an executing forward endpoint and without a generic `/api/{**path}` pass-through. The rationale: until user authorization (roles + subtree) is enforced at the BFF, a session-gated pass-through is an authorization gap — any logged-in user could trigger arbitrary Plans `/api` operations carrying an Internal JWT that Plans executes on service trust. The mechanism must not exist without its control.

- **Service identity only, mirroring Enforcement.** `InternalJwtGenerator` mints an HS256 token (issuer `bff`, audience `plans`, subject `bff-service`, 5-minute lifetime) over the shared secret, exactly as Enforcement does ([ADR-009](009-service-to-service-auth.md)). It carries no user, tenant, or role claims, so it can never satisfy Plans' user-facing policies — user authorization stays the BFF's job.

- **Per-request token attachment.** The token is attached by a `DelegatingHandler` on a named `HttpClient` ("Plans"), not by mutating `HttpClient.DefaultRequestHeaders` — the client is reused across concurrent requests, and each call gets its own fresh, short-lived token in isolation.

- **Plans admits the BFF as a second Internal-scheme caller.** Plans' Internal `JwtBearer` scheme now validates `ValidIssuers` `["enforcement", "bff"]`; `MapInboundClaims` is disabled so raw JWT claim names are kept and `sub` identifies the calling service. The Keycloak user scheme and the Internal scheme stay mutually exclusive, as for the Enforcement edge.

- **The edge is verified against an Internal-scheme endpoint.** A dedicated, side-effect-free `/internal/ping` on Plans sits behind `Policies.Internal` (never anonymous — an anonymous ping would verify nothing) and echoes the caller's subject. The BFF exposes a session-gated `GET /diagnostics/plans-edge` (`RequireAuthorization` + `AsBffApiEndpoint`, so an unauthenticated session is rejected with 401 rather than redirected) that calls it and reports which service identity was admitted. This is a fixed verification call, not a forward of user operations.

- **The executing forward is M8 work.** The first executing forward endpoint, the BFF authorization layer, and the first concrete admin route (tenant creation) land together in M8; the end-to-end auth-flow integration tests are #186.

### Same-origin serving as realized (#169)

The same-origin topology was wired so the API and the SPA share one origin, with the SPA shell loading anonymously.

- **Static assets are served before authentication.** `UseStaticFiles()` runs ahead of the auth middleware so the SPA shell and its assets load anonymously; the app then calls `/bff/user`, gets a 401 when no session exists, and drives the login flow itself. Requiring auth on the shell would redirect to OIDC before the SPA could ever load.

- **A SPA fallback resolves deep links.** `MapFallbackToFile("index.html")` runs last and only when no other endpoint matched, so client-side deep links (e.g. `/tenants/123`) survive a browser refresh instead of 404-ing, while the API surface (`/bff/*`, `/signin-oidc`, `/diagnostics/*`, `/health`) keeps matching first. A placeholder `index.html` is served until the real Angular 21 build output replaces it (#171); the serving plumbing is unchanged by that swap.

- **Verified at runtime.** `/` and deep links return the bundle (`text/html`), `/health` stays JSON, and `/bff/user` and `/diagnostics/plans-edge` stay 401 — confirming static and API coexist on one origin.

---

## Consequences

### Benefits

- **XSS token exfiltration is eliminated, not mitigated.** No access or refresh token is ever reachable by browser JavaScript. The worst an XSS can do is ride the existing session for the duration of the page — it cannot steal a portable, long-lived credential. For a reseller-scoped panel this is the decisive property.

- **One frontend contract.** The browser talks to a single origin. Plans, Usage, and Enforcement are reached through the BFF, which aggregates and forwards. No CORS configuration on the individual services for frontend traffic, and no direct frontend coupling to three separate service contracts.

- **Reuses existing service-auth.** BFF → service calls use the same Internal-JWT machinery already built and documented in [ADR-009](009-service-to-service-auth.md). No new transport-level plumbing for the backend hop.

- **Closes a deferred V1 requirement.** Cookie-based auth was a required feature postponed from V1. The BFF delivers it as the natural mechanism rather than as a bolt-on.

### Trade-offs

- **An additional service to operate.** The BFF is a new process in Docker Compose with its own lifecycle, configuration, and failure mode. If the BFF is down, the frontend is down — it is a hard dependency for all admin traffic, not a degradable one.

- **CSRF is now in scope.** Cookie auth reintroduces CSRF, absent under bearer-token auth. It is handled with Duende's static custom-header check (`X-CSRF: 1`), but every state-changing route must honor it; a mutating route reachable without the header is a defect. This is a standing implementation constraint, not a one-time setup — and it assumes all mutating traffic flows through Duende's proxy/forward path.

- **A second synchronous edge to Plans.** [ADR-009](009-service-to-service-auth.md) named "a second synchronous edge appears" as a trigger to revisit mTLS. The BFF → Plans edge is exactly that. For now the shared-secret Internal JWT remains acceptable — the deployment context (no mesh, small team) is unchanged — but the synchronous surface is now two edges, not one, and the case for transport-level identity has grown by that increment.

- **A library dependency on a security-critical path.** Choosing Duende over hand-rolled means a third-party library sits on the authentication path. This is the deliberate inverse of the [ADR-005](005-mediator-abstraction.md) mediator decision, justified by the pattern's non-trivial security surface. The dependency must be kept current, and a future license change (as happened with MediatR, the trigger for [ADR-005](005-mediator-abstraction.md)) would force a re-evaluation.

### When to revisit

- **Duende's license terms change.** If the free development/personal tier is withdrawn or narrowed such that a public portfolio repo no longer qualifies, re-evaluate against hand-rolled OIDC. The MediatR precedent ([ADR-005](005-mediator-abstraction.md)) shows this is a real risk for libraries on a core path.
- **The synchronous surface grows further.** With the BFF, Plans now has two synchronous callers. A third edge — or a zero-trust requirement — moves mTLS or asymmetric per-service keys from "disproportionate" to "warranted," per [ADR-009](009-service-to-service-auth.md).
- **The frontend needs to be consumed by non-browser clients.** The BFF is optimized for a browser session. If a mobile or third-party client later needs the same admin surface, a token-based path may have to coexist with the cookie session, changing the calculus.
- **SSR or multi-origin deployment becomes a requirement.** The same-origin, static-SPA assumption underpins the cookie scoping and the no-CORS benefit. Server-side rendering or splitting the frontend onto a separate origin would reopen both.