# ADR-014: Rails frontend replaces Angular and the BFF

**Date:** 2026-12-18 **Status:** Accepted

---

## Context

The Angular admin client renders the interface and manages frontend state, while the ASP.NET Core BFF owns browser sessions, user authorization, and calls to the backend services.
The [Rails frontend implementation plan](../plan-rails-frontend-en.md) calls for preserving functional parity while giving the admin interface its own pixel-art design.

## Migration rationale

Tenant navigation, plan management, and the enforcement demo fit a server-rendered application with HTML updates for interactive controls.
Rails and Hotwire let MetricGate maintain views, interactions, and API orchestration within the same application.
Turbo can update parts of the page from server-rendered responses, reducing the browser-side state that the Angular client manages today.
This consolidates the frontend while preserving the responsibilities of the .NET services and the existing server-side trust boundary.

---

## Decision

Replace the Angular admin client and ASP.NET Core BFF with a Rails application using Hotwire once the migration plan's parity, authorization, and integration gates pass.
Rails owns presentation, orchestration of API calls, session management, and user authorization.
Business logic and business data stay entirely in the .NET services, and Rails has no business database.

1. **User authorization.** Rails takes over the BFF's role as the trust anchor for user authorization and enforces the role gate and subtree containment before forwarding protected operations.
   Port both checks to Ruby and require test parity with the relevant unit and integration cases in `Tests.Bff`.
2. **Usage service endpoints.** Add service-authenticated `/internal/*` endpoints to Usage, starting with `GET /internal/reports/usage/{tenantId}`.
   This is a small backend change, and the usage statistics UI is new scope after parity and cutover.
3. **Service identity.** Rails uses issuer `web` with its own signing secret.
   Plans and Usage resolve the signing key per issuer, and issuer `bff` and its signing key are removed at cutover.

### Relationship to existing ADRs

- [ADR-010](010-frontend-auth-bff.md) remains valid in principle because OIDC tokens are held only on the server.
  Rails stores the tokens in its server-side session and issues a browser cookie containing only the session ID.
- [ADR-011](011-frontend-state-data-fetching.md) becomes obsolete at cutover, when the Angular client is removed.
- [ADR-012](012-bff-user-authorization.md) remains the basis for separating user authorization from service authentication.
  This ADR replaces its implementation by moving the user authorization checks from the .NET BFF to Ruby in Rails.
- [ADR-013](013-subtree-containment.md) continues to apply analogously in Rails.
  Read and mutation paths share one pure containment predicate, and each path acquires hierarchy data and applies the predicate separately.

---

## Consequences

- Rails can evolve the admin interface while the .NET services retain ownership of their business rules and data.
- Plans and Usage see only the service identity on their internal endpoints, so a missing Rails authorization check can bypass subtree isolation.
  The authorization parity suite is required before cutover.
- The migration adds a Ruby runtime and requires rebuilding the admin workflows and their tests before removing the existing frontend.
