# V2: Admin frontend and BFF

V2 ([v2.0.0](https://github.com/goldbarth/MetricGate/releases/tag/v2.0.0)) added the auth-bearing frontend tier: an ASP.NET Core **BFF** (Backend-for-Frontend) and an **Angular/TypeScript** admin client.
A Rails application is replacing both ([ADR-014](adrs/014-rails-frontend.md), [implementation plan](plan-rails-frontend-en.md)).
This page keeps the V2 description and its local setup until the cutover.

## What V2 contains

V2 treats the frontend tier as security surface, not decoration.
A reseller admin manages foreign sub-tenants and assigns plans, so the tier carries real reseller rights.

**BFF (`src/Bff`).**
A single Duende.BFF process.
It terminates the browser session cookie, holds all OIDC tokens **server-side** (the browser never receives token material), and forwards to the backend services with the Internal-JWT pattern from [ADR-009](adrs/009-service-to-service-auth.md).
It serves the built Angular bundle from the same origin, so the frontend has one contract and no CORS.
State-changing calls are CSRF-protected by a static `X-CSRF: 1` header.
Why a BFF rather than tokens in the browser: [ADR-010](adrs/010-frontend-auth-bff.md).
User authorization (role and subtree containment) is enforced **at the BFF** before any forward: [ADR-012](adrs/012-bff-user-authorization.md), [ADR-013](adrs/013-subtree-containment.md).

**Angular admin client (`src/Web/Admin`).**
A zoneless, signal-first Angular 21 app.
It renders the tenant hierarchy as a navigable subtree, and the plan surface as definition, assignment, and an inheritance view showing each tenant's limits under its parent ceiling.
Data fetching is signal-first with `httpResource`; RxJS is reserved for the one genuinely time-dimensioned feature below.
The state and data-fetching split is [ADR-011](adrs/011-frontend-state-data-fetching.md).
Backend `ProblemDetails` is parsed into defined form- and field-level UI states, with no silent failures on any error path.

**Demo widget (check path).**
The frontend includes an enforcement demo.
It fires requests at the Enforcement `/check` API **through the BFF** using the seeded demo key, and renders each decision (allow or deny with its reason) together with the remaining counter state (rate-limit tokens and monthly-quota remainder).
A **live history** accumulates results over time.
It plots the token bucket refilling in the gaps between requests and the fixed window stepping down as it is consumed, which makes the two counter strategies ([ADR-004](adrs/004-counter-strategy.md)) legible across requests.
The demo key is documented under [Demo API key](../README.md#demo-api-key-check-path); the widget calls it via the BFF so the key stays server-side.

## Running the BFF and frontend

The backend stack from the [quick start](../README.md#try-it) runs without any of this.
The steps here are only needed to exercise the **V2 admin frontend and its login flow**: the BFF, Keycloak OIDC, and the Angular client.
They are **one-time local setup**; after the first run they are not repeated.

The BFF holds the OIDC tokens server-side and issues the browser an httpOnly session cookie ([ADR-010](adrs/010-frontend-auth-bff.md)).
Two consequences of that design require local setup.
The session cookies are `Secure`, so the BFF must be reached over HTTPS even in development.
The OIDC issuer must be identical as seen by the browser and by the BFF container, or token validation fails on an `iss` mismatch.

**One-time setup:**

| # | Step | Why |
|---|---|---|
| 1 | Export and trust a dev cert the container can load (commands below) | The BFF serves HTTPS on `:7003`; without a trusted cert the browser rejects it and the `Secure` session cookies never persist |
| 2 | Add `127.0.0.1 keycloak` to your hosts file (`/etc/hosts`, or `C:\Windows\System32\drivers\etc\hosts`) | The browser and the BFF container must resolve Keycloak under the **same** name (`keycloak:8080`) so the token's `iss` matches what the BFF validates |

Step 1: export the dev cert to the mounted path, trust it, and make it readable by the container's non-root user:

```bash
dotnet dev-certs https -ep ~/.aspnet/https/aspnetapp.pfx -p devcert
dotnet dev-certs https --trust
chmod 644 ~/.aspnet/https/aspnetapp.pfx
```

In your `.env`, set `BFF_HTTPS_CERT_PASSWORD=devcert` (matching the password above) and `BFF_PORT=7003` (it must match the realm's redirect origin, see `.env.example`).

**Then:**

```bash
docker compose --profile v2 up -d   # starts the V1 stack plus the BFF
```

| Surface | URL |
|---|---|
| Admin frontend (via BFF) | https://localhost:7003 |
| BFF health | https://localhost:7003/health |

**Verify the login round-trip:** open `https://localhost:7003`, log in as the seeded reseller against Keycloak, and confirm you land back in the admin shell authenticated.
If the browser returns to the login page instead, the session cookie did not survive.
Check that step 1's cert is trusted and that you reached the BFF over **https**, not http.

> **Two address worlds, kept separate.**
> Host ports (`:7003` BFF, `:5000`-`:5002` services, `:8080` Keycloak) are for the browser and for running a service from source via `dotnet run`.
> Service names (`plans-api:8080`, `keycloak:8080`) are for container-to-container traffic inside Compose.
> The BFF's external origin (`:7003`) governs cookie scope and the Keycloak redirect URIs; the Keycloak issuer (`keycloak:8080`) governs token validation.
> These are different addresses for different purposes; do not collapse them.

Use `docker compose --profile v2 --profile rails up -d` to run the V2 frontend and the Rails frontend side by side.
