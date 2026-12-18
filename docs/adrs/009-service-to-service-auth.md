# ADR-009: Service-to-Service Authentication — mTLS vs Internal JWT

**Date:** 2026-06-02
**Status:** Accepted

---

## Context

MetricGate has exactly one synchronous service-to-service edge: Enforcement calls Plans over HTTP on a cache miss ([ADR-006](006-service-communication.md)). That edge exposes an internal endpoint — `/internal/resolve/{apiKeyHash}` — which returns authoritative tenant identity and plan limits. The endpoint must answer **only** to a trusted internal caller. If any party that can reach Plans on the network could call it, the resolution path would leak tenant and plan data and could be abused to probe API key hashes.

This is a different problem from end-user authentication. End users authenticate against Keycloak and present OIDC bearer tokens; those tokens carry tenant and role claims and drive the tenant-subtree authorization policies. A Keycloak user token must **never** be accepted as proof of being the Enforcement service, and the internal resolution endpoint must **never** be reachable with a user token. Service identity and user identity are separate trust domains.

Two mechanisms were considered for proving service identity on this edge:

1. **mTLS** — mutual TLS. Each service presents a client certificate; the callee validates it against a trusted CA. Identity is established at the transport layer before any HTTP request is processed.
2. **Internal JWT** — the caller mints a short-lived signed token asserting its identity; the callee validates the signature, issuer, audience, and expiry at the application layer.

The deployment context that shapes the choice: a small team, services running under Docker Compose in development and a single orchestrated cluster in production, **no service mesh**, and — at present — a single synchronous edge to secure. There is no existing internal PKI or certificate-rotation automation.

---

## Decision

We authenticate the Enforcement → Plans edge with an **Internal JWT** (HS256, shared symmetric secret).

### Option A — mTLS (rejected for now)

| | |
|---|---|
| **Strengths** | Identity proven at the transport layer, before the application sees the request. Strong, well-understood, mesh-native. Per-service certificates give each instance a distinct identity. No secret travels in the request. |
| **Costs** | Requires a PKI: a CA, certificate issuance, distribution, and rotation. Without a service mesh (Istio/Linkerd) or an automated issuer (e.g. SPIFFE/cert-manager), this is manual operational burden. Certificate expiry becomes an outage class. Local development and integration tests (Testcontainers) need certificates wired into every service. |
| **Verdict** | The cost is justified at many edges or under a zero-trust mandate. At a **single** synchronous edge, with no mesh and no existing PKI, it is disproportionate. |

### Option B — Internal JWT (chosen)

| | |
|---|---|
| **Strengths** | No PKI. A shared secret in configuration is enough. Validation reuses the same `JwtBearer` machinery already present for Keycloak tokens, as a second authentication scheme. Trivial to wire into local dev and integration tests. Short token lifetime bounds replay exposure. |
| **Costs** | Symmetric HS256 means **both** services hold the same secret — there is no per-instance identity, and a leak on either side compromises the edge. The secret must be rotated manually. The token is a bearer credential: anyone who captures one can replay it until it expires. |
| **Verdict** | Matches the deployment context: one edge, no mesh, small team. The trade-offs are acceptable and bounded, and the implementation is already in place. |

### Implementation of the chosen path

**Minting (Enforcement).** `InternalJwtGenerator` mints an HS256 token per outbound call:

- Issuer `enforcement`, audience `plans`, subject `enforcement-service`
- Lifetime **5 minutes** (`TokenLifetime`)
- Signed with `PlansClientOptions.InternalJwtSecret` (`SymmetricSecurityKey`, `HmacSha256`)

`PlansHttpClient` attaches the token as a `Bearer` header on each request to `/internal/resolve/{apiKeyHash}`.

**Validation (Plans).** A dedicated `Internal` `JwtBearer` scheme (`AuthSchemes.Internal`), registered alongside the default Keycloak scheme, validates:

- `ValidateIssuer` → `enforcement`
- `ValidateAudience` → `plans`
- `ValidateIssuerSigningKey` → symmetric key resolved per issuer from config `Internal:Keys:{issuer}` (`IssuerSigningKeyResolver`, #242; previously one shared `Internal:JwtSecret`)
- `ValidateLifetime` → true, with `ClockSkew` of 30 seconds
- No `Authority`/metadata — the symmetric secret is self-contained, no Keycloak round-trip

**Authorization (Plans).** The internal resolution endpoint is guarded by the `Internal` policy (`Policies.Internal`), which requires the `Internal` authentication scheme. A Keycloak user token cannot satisfy this policy, and the internal token cannot satisfy the user-facing tenant policies — the two schemes are mutually exclusive by design.

**Secret distribution.** Each caller's secret is configured on both sides: `Internal:Keys:enforcement` (Plans) and `PlansClient:InternalJwtSecret` (Enforcement). Since #242, Plans holds one key per issuer (`Internal:Keys:enforcement`, `Internal:Keys:bff`, `Internal:Keys:web`) and validates a token only with the key of its own issuer; an issuer with an empty or missing key is rejected, with no fallback to another issuer's key. Since #243, Usage registers the same Internal scheme for issuer `web` only (audience `usage`, key `Internal:Keys:web`, the same `web` secret as Plans) and guards `GET /internal/reports/usage/{tenantId}` with its own `Policies.Internal`. In production the keys are supplied via environment variables / secret store, never committed. The development values live in `appsettings.Development.json`.

---

## Consequences

### Benefits

- **No PKI to operate.** The edge is secured with a single shared secret and configuration, not a certificate authority, issuance pipeline, or rotation automation. This is the right amount of machinery for one synchronous edge.

- **Reuses existing infrastructure.** Validation is a second `JwtBearer` scheme — the same primitive already used for Keycloak. No new transport-layer plumbing, no custom middleware. Local dev and Testcontainers integration tests authenticate exactly as production does, with a test secret.

- **Service and user trust domains are cleanly separated.** The internal endpoint accepts only the `Internal` scheme; user endpoints accept only the Keycloak scheme. A user token can never reach `/internal/resolve`, and the service token carries no tenant/role claims that could satisfy a user policy. The separation is enforced by the policy, not by convention.

- **Replay exposure is bounded.** A 5-minute lifetime plus 30-second clock skew means a captured token is useful only briefly. There is no long-lived service credential in flight.

### Trade-offs

- **Symmetric secret = shared blast radius.** HS256 means both services hold the same key. There is no per-instance or per-service identity — Plans cannot distinguish *which* Enforcement instance called, only that the caller holds the secret. A leak on either side compromises the edge until the secret is rotated everywhere. mTLS with per-service certs would not have this property.

- **Rotation is manual and not zero-downtime.** Rotating the secret requires updating both sides. Because validation accepts a single signing key, a naive rotation has a window where one side has the new secret and the other the old, producing 401s. A zero-downtime rotation needs the validator to accept two keys during a transition — not currently implemented. For now, rotation is a coordinated config change, acceptable given the change is rare.

- **Bearer tokens are replayable within their lifetime.** Anyone who captures a token in transit can replay it for up to ~5.5 minutes. This is mitigated by TLS on the wire (the token never travels in cleartext) but not eliminated. mTLS would bind identity to the connection and remove replay entirely.

- **No revocation.** A leaked token cannot be revoked before it expires; the only response is secret rotation, which invalidates all tokens at once. Given the short lifetime, the exposure window without rotation is small.

### When to revisit

- **A second synchronous edge appears.** Each new edge added to the synchronous surface ([ADR-006](006-service-communication.md)) increases the value of transport-level identity and the cost of shared-secret sprawl. Two or three edges is the point to re-evaluate mTLS seriously.
- **A service mesh is adopted.** If the deployment moves to a mesh (Istio/Linkerd) or gains an automated certificate issuer (SPIFFE/cert-manager), mTLS becomes nearly free operationally and should replace the Internal JWT — the main reason for rejecting it disappears.
- **A zero-trust or per-instance-identity requirement lands.** If compliance requires that Plans cryptographically distinguish individual callers, or that service credentials be non-replayable, the symmetric-secret model no longer suffices and mTLS (or asymmetric RS256 with per-service keys) is required.
- **Zero-downtime rotation becomes a hard requirement.** If the edge cannot tolerate a coordinated-rotation window, extend the `Internal` scheme to validate against two signing keys during a transition before this becomes urgent.
