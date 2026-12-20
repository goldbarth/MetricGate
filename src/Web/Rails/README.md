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

## Login

Users log in via OIDC against the Keycloak client `metricgate-web` (`config/initializers/omniauth.rb`):
Authorization Code flow with PKCE (`S256`), `state` and `nonce`.
`/login` posts to `/auth/openid_connect` with a CSRF token; GET on that path does not start the flow.
The callback exchanges the code server-side, verifies the ID and access tokens against the realm JWKS,
rotates the session ID and stores the user (subject, MetricGate realm roles, `tenant_id`) and the tokens in the Redis session.
Callback errors render a login error page with a retry link.
Every controller requires a logged-in user unless it skips `require_login`; unauthenticated requests are redirected to `/login`.

The browser and the container must reach Keycloak under the same issuer: add `127.0.0.1 keycloak` to `/etc/hosts` (see the repository README).

| Variable | Default | Purpose |
|---|---|---|
| `OIDC_ISSUER` | `http://keycloak:8080/realms/metricgate` | Realm issuer, used for discovery |
| `OIDC_CLIENT_ID` | `metricgate-web` | Keycloak client |
| `OIDC_CLIENT_SECRET` | none | Client secret; without it Keycloak rejects the code exchange |
| `OIDC_REDIRECT_URI` | `https://localhost:7004/auth/openid_connect/callback` | Registered redirect URI |

## Checks

```sh
bin/rails test
bin/rails test:system
bin/rubocop
bin/brakeman --no-pager
bin/bundler-audit
bin/ci             # all of the above plus the importmap audit
```

The request tests use an in-memory Redis fake.
The check against a real Redis is opt-in, for example against the compose `redis` service:

```sh
RAILS_LIVE_REDIS=1 REDIS_URL=redis://localhost:$REDIS_PORT bin/rails test test/integration/redis_session_store_live_test.rb
```
