# ADR-012: User Authorization Enforcement at the BFF

**Date:** 2026-06-04 **Status:** Accepted

---

## Context

[ADR-010](010-frontend-auth-bff.md) established that the admin frontend authenticates through a BFF: the browser holds an httpOnly session cookie, the BFF holds the OIDC tokens, and the BFF calls the backend services using the Internal-JWT pattern from [ADR-009](009-service-to-service-auth.md). That settled *how the user logs in* and *how the BFF proves it is the BFF*. It did not settle a distinct question that surfaces the moment the BFF forwards a real admin action to Plans: **where user authorization is enforced.**

The two questions are easy to conflate but are separate trust concerns:

- **Service identity** — *who is calling?* Answered by the Internal JWT: issuer `bff`, validated by Plans. It proves the caller is the BFF and nothing more.
- **User authorization** — *on whose behalf, and may they?* Whether the logged-in reseller admin is allowed to create *this* sub-tenant, assign *this* plan, within *their* subtree. This rests on user roles (`RootAdminOnly`, `TenantAdmin`, `ResellerOrAbove`) and the subtree resource check.

The conflict is structural. By deliberate design in [ADR-009](009-service-to-service-auth.md), the Internal JWT carries **no** user, tenant, or role claims, and Plans' admin endpoints (`/api/tenants`, `/api/plans`, …) are guarded by the Keycloak authentication scheme plus user-role policies and the subtree `IAuthorizationHandler` (V1 issues #14, #15). Only `/internal/resolve` accepts the Internal scheme. A BFF-minted Internal JWT therefore *cannot* satisfy the admin endpoints' user-role policies — wrong scheme, no roles. Forwarding a user action as a pure service token would be rejected by Plans as written.

Two facts constrain the resolution:

1. **Plans' admin endpoints are reachable only through the BFF.** There is no supported direct-to-Plans admin path (no tooling, no second client). Whatever enforces user authorization for admin operations, it does not have to be Plans — because nothing reaches those endpoints except via the BFF.
2. **The subtree authorization is the system's most security-sensitive logic.** It is what keeps one reseller from touching another's tenants. Tenant isolation is non-negotiable; wherever this check lives, it must be hardened and tested to the same standard as the V1 handler it derives from.

---

## Decision

**User authorization is enforced at the BFF. Plans retains only service identity for the admin path.**

The BFF holds the session and therefore knows the logged-in user's roles and tenant. Before forwarding a mutating admin action, the BFF checks — against the same role and subtree rules expressed in V1 (#14, #15) — whether the logged-in user may perform it. Only after that check passes does the BFF call Plans with a pure Internal JWT (issuer `bff`, no user claims). Plans trusts the BFF as a legitimate service caller and executes the operation without re-deriving user roles.

### Option A — BFF enforces, Plans is service-only (chosen)

|               |                                                                                                                                                                                                                                                                                                                                  |
| ------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Strengths** | Keeps [ADR-009](009-service-to-service-auth.md) fully intact — the Internal JWT carries no user claims, service and user trust domains stay separate. The BFF is already the session holder and aggregation anchor; translating user context into service calls is precisely a BFF's job. Plans' admin endpoints need no scheme change. |
| **Costs**     | The subtree/role authorization that lived in Plans (V1 #15) moves to the BFF for the admin path. The BFF becomes the **single** point that enforces "may this user touch this tenant?" — a bug there is a full bypass of subtree isolation, not a defense-in-depth gap. The check must be hardened and tested to the V1 standard. |
| **Verdict**   | Correct given that Plans' admin endpoints are reachable only through the BFF. With no direct-to-Plans admin path, dual enforcement would be redundant machinery; single enforcement at the trust anchor is coherent — provided it is hardened accordingly.                                                                          |

### Option B — Internal JWT carries user claims (rejected)

|               |                                                                                                                                                                                                                                                              |
| ------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Strengths** | One token type for all BFF → Plans calls. Plans keeps enforcing user authorization natively, so the security-sensitive subtree check stays where it was proven in V1, with the BFF adding no new authorization surface.                                       |
| **Costs**     | Bends [ADR-009](009-service-to-service-auth.md): the Internal JWT would now carry user/tenant/role claims, dissolving the clean separation it deliberately established. Plans' admin endpoints would have to accept the Internal scheme *and* enforce roles from it — two schemes over the same endpoints. The "service identity carries no user claims" invariant is gone. |
| **Verdict**   | Rejected. It re-couples the two trust domains that [ADR-009](009-service-to-service-auth.md) separated on purpose, for a benefit (keeping enforcement in Plans) that the "admin only via BFF" topology makes unnecessary.                                      |

### Option C — Forward the user's Keycloak token (rejected)

|               |                                                                                                                                                                                                                                          |
| ------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Strengths** | Simplest correctness: Plans enforces user roles natively against a real user token, no logic moves anywhere, no token-minting for the user dimension.                                                                                    |
| **Costs**     | Contradicts [ADR-010](010-frontend-auth-bff.md). The point of holding tokens server-side is that the user token does not travel as a portable credential; forwarding it to Plans makes it a cross-service bearer credential again and re-blurs the trust-domain boundary [ADR-009](009-service-to-service-auth.md) drew. It also re-opens the question [ADR-009](009-service-to-service-auth.md) closed: that a user token must never be what authenticates a service-to-service hop. |
| **Verdict**   | Rejected. No compensating benefit justifies undoing the token-confinement that motivated the BFF in the first place.                                                                                                                     |

### Implementation of the chosen path

**Where the check lives.** The BFF resolves the logged-in user's roles and tenant from the session (claims minted by Keycloak). For each mutating admin route it proxies, it applies the corresponding rule: role gate (`RootAdminOnly` / `TenantAdmin` / `ResellerOrAbove`) and, where the operation targets a specific tenant or plan, the subtree check — the target resource must lie within the caller's subtree. This is the same logic as Plans' V1 `IAuthorizationHandler` (#15), now applied at the BFF for the admin path.

**What Plans sees.** Plans receives a pure Internal JWT (issuer `bff`, audience `plans`, no user claims), validated exactly as the Enforcement → Plans edge in [ADR-009](009-service-to-service-auth.md). Plans executes the operation on the strength of service identity; it does not re-derive user roles for BFF-originated admin calls.

**Subtree data for the check.** The BFF needs the caller's subtree to evaluate the resource check. It resolves this the same way the rest of the system does — the hierarchy is owned by Plans. Whether the BFF reads it via a dedicated internal Plans endpoint or caches a resolved subtree is an implementation detail of the M8/M9 work, not a trust decision; either way the authoritative source is Plans.

**Failure is a clean 403.** A user attempting an operation outside their role or subtree is rejected by the BFF with a 403 before any Plans call is made. The unauthorized action never reaches Plans.

**How Plans accepts the writes.** Plans exposes parallel Internal-scheme write endpoints (`POST /internal/tenants`, …) under `Policies.Internal`, mirroring the read side (`/internal/tenants/{id}/subtree`). The whole BFF → Plans edge — read and write — runs over the one `/internal/*` pattern, a single trust domain with a single scheme. The V1 user-facing admin routes (`/api/tenants`, …) with their Keycloak role policies are **deliberately retained, not removed** — they become clientless but stay intact. Retention is the cheap, reversible choice: it keeps the V1 authorization tests green (they still exercise a real route), avoids a breaking change to V1 semantics, and — most importantly — preserves Plans' own user-authorization logic as a reactivation path for the revisit conditions below. Removing the Keycloak routes would make the single-enforcement trade-off irreversible: the second line of defense would be deleted, not merely dormant. The redundancy is documented rather than eliminated.

---

## Consequences

### Benefits

- **[ADR-009](009-service-to-service-auth.md) stays intact.** The Internal JWT keeps carrying no user claims; service and user identity remain separate trust domains. The decision in this ADR is additive — it places user enforcement at the BFF — rather than a rewrite of the service-auth model.

- **The BFF does what a BFF is for.** Translating an authenticated user session into authorized service calls is the pattern's core purpose. Enforcement sits with the component that holds the session and already aggregates the backend.

- **Plans' admin surface is simpler on the BFF path.** No dual-scheme acceptance, no per-call role derivation from a service token. Plans' admin endpoints answer to the BFF as a trusted caller.

### Trade-offs

- **The BFF is a single point of authorization for admin operations.** Because Plans no longer re-checks user roles on the BFF path, a flaw in the BFF's authorization is a full bypass of subtree isolation — not merely a missing second layer. This is the central cost. It is acceptable only if the BFF's enforcement is hardened and tested to the standard of the V1 Plans handler (#15): every "reseller cannot touch a foreign sub-tenant → 403" case that was a Plans test in V1 must exist as a BFF integration test in V2.

- **Security-sensitive logic moved tiers.** The subtree resource check, proven in Plans in V1, is re-expressed at the BFF. Re-expression risks drift — the two must encode the same rule. The mitigation is explicit test parity, not trust that the logic was copied faithfully.

- **No defense in depth on the admin path.** With enforcement only at the BFF, there is no second barrier if the first fails. This is the deliberate consequence of "admin reachable only via BFF": single enforcement is coherent precisely because there is a single path. The moment a second path to Plans' admin endpoints appears, this trade-off is invalid.

### When to revisit

- **A direct-to-Plans admin path appears.** If tooling, a migration job, or a second client ever needs Plans' admin endpoints without going through the BFF, single enforcement at the BFF is no longer sufficient — Plans must re-acquire user authorization (Option B becomes necessary), because the "only via BFF" premise is broken. The retained `/api/*` Keycloak routes are the reactivation path: they are re-enabled rather than rebuilt.
- **Defense in depth becomes a requirement.** If a security review or compliance mandate requires that no single component's failure can bypass tenant isolation, enforcement must exist at both the BFF and Plans, which means giving Plans user context (Option B) in addition to the BFF check. Again, the dormant `/api/*` routes make this a reactivation, not a rewrite.
- **The BFF authorization and the Plans V1 handler drift.** If the two encodings of the subtree rule diverge in behavior, consolidate to one authoritative implementation shared across tiers rather than maintaining two.
