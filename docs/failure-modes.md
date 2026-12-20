# Failure Modes

How MetricGate behaves when a dependency fails, and where each behavior is tested (#55).
The guiding principle: a single dependency outage degrades the affected path, it does not
take the service down.

| Failure | Service | Behavior | Severity |
|---|---|---|---|
| Plans unreachable | Enforcement | Serve stale cached resolution, extend its TTL | Degraded |
| Redis unreachable | Enforcement | Bypass cache, resolve directly from Plans | Degraded |
| Kafka unreachable | Enforcement | Buffer usage events in the outbox, drain on recovery | Degraded |
| Hierarchy cycle attempt | Plans | Reject the operation with `tenant.cycle` | Rejected (by design) |
| Redis unreachable | Web (Rails) | Requests that need a session render the Unavailable state (503) | Unavailable |
| Keycloak unreachable or rejects the login | Web (Rails) | The OIDC callback renders the login error page (401) with a retry link; no session is created | Rejected |
| Keycloak unreachable or rejects the revocation on logout | Web (Rails) | The session is deleted locally and the browser is redirected; the failure is logged | Degraded |
| Keycloak unreachable during token refresh | Web (Rails) | Renders the Unavailable state (503); the session is kept | Unavailable |
| Keycloak rejects the token refresh | Web (Rails) | Deletes the session and redirects to login | Rejected |

## Plans unreachable → Enforcement serves stale cache

On a cache-miss or stale-entry refresh, `RedisKeyResolutionService` calls Plans over HTTP.
When Plans is unreachable:

- **Stale entry present:** the stale resolution is returned and its TTL is extended
  (`StaleTtlExtension`, 5 min), so Enforcement keeps answering until Plans recovers.
- **No entry (cold miss):** the resolver returns `null`, which `CheckService` surfaces as a
  deny (`unknown_key`) — there is no data to authorize against.

The HTTP client also has resilience (timeout, 1 retry, circuit breaker) configured in
`Enforcement.Infrastructure.DependencyInjection`. The `/health` `plans` check reports Degraded.

Tested: `Tests.Enforcement.Integration/Cache/KeyResolutionCacheTests.cs`
(`...StaleCache_PlansUnavailable_ReturnsStaleResult`, `...PlansUnavailable_CacheEmpty_ReturnsNull`).

## Redis unreachable → Enforcement resolves directly from Plans

`RedisKeyResolutionService` wraps the cache read; a `RedisException` is caught and the resolver
degrades to a direct Plans call (uncached). Cache writes are best-effort — a Redis write failure
never drops a valid Plans resolution. If Redis **and** Plans are both down, the resolver returns
`null` (deny) rather than throwing. The Redis multiplexer is built with
`AbortOnConnectFail=false` (#67) so the service boots and keeps retrying even if Redis is down at
startup. The `/health` `redis` check reports Degraded.

Tested: `Tests.Enforcement.Unit/Check/RedisKeyResolutionServiceTests.cs`
(`RedisDown_DegradesToDirectPlansCall`, `RedisDown_AndPlansDown_ReturnsNull`).

## Kafka unreachable → usage events buffer in the outbox, drain on recovery

`OutboxUsageEventPublisher` publishes usage events to Kafka inline. On a publish failure the
event is written to the Enforcement outbox table instead (bounded by `MaxBufferSize`; once full,
new events are dropped with a warning rather than growing unbounded). `UsageEventOutboxWorker`
drains buffered events to Kafka once it recovers, preserving per-tenant order via the partition
key. Redelivery is idempotent (producer-stamped `EventId`, #46).

Tested: `Tests.Enforcement.Integration/Messaging/KafkaOutageToleranceTests.cs`
(`...KafkaDown_BuffersEventInOutbox`, `...KafkaDown_BufferFull_DropsEvent`,
`OutboxPublisher_OnKafkaRecovery_DrainsEventsToKafkaInOrder`).

## Redis unreachable → Rails renders the Unavailable state

Rails sessions live in Redis (`RedisSessionStore`), so there is no session data to fall back to.
A Redis connection error while reading the session is rescued in `ApplicationController`
and renders the Unavailable page with HTTP 503 instead of a 500 stack trace. The client
connects with 1 s timeouts and no reconnect attempts, so an outage surfaces quickly. A
failed session write is logged and the session is not saved. `/up` does not use the session
and stays healthy.

Tested: `src/Web/Rails/test/integration/session_lifecycle_test.rb`
(`Redis down returns the unavailable state`, `Redis down on a mutating request returns the unavailable state`).

## Keycloak unreachable or login rejected → Rails renders the login error page

The code exchange runs server-side in the OmniAuth callback. A Keycloak error response, a
`state` mismatch, a rejected code exchange or a token that fails verification ends in
`SessionsController#failure`: HTTP 401, a generic message and a link back to `/login`.
Exceptions the strategy does not report itself, such as an unreachable token endpoint, are
caught by `OidcCallbackGuard` and render the same page instead of a stack trace. No
authenticated session is created and only the error type is logged.

Tested: `src/Web/Rails/test/integration/oidc_login_test.rb`
(`callback with a mismatching state …`, `rejected code exchange …`, `unreachable token endpoint …`).

## Keycloak unreachable or revocation rejected on logout → Rails logs out locally

Logout revokes the refresh token at the Keycloak revocation endpoint before it deletes the
session. An error response or an unreachable endpoint does not stop the logout: the Redis
session is deleted, the session cookie is expired and the browser is redirected to the
end-session endpoint. If discovery itself fails, the browser is redirected to the post-logout
URI instead. The log records only the HTTP status or the error class, never token content.
The refresh token then stays valid at Keycloak until it expires.

Tested: `src/Web/Rails/test/integration/oidc_logout_test.rb`
(`revocation endpoint returning 500 …`, `unreachable revocation endpoint …`, `unavailable discovery …`).
## Token refresh fails → Rails renders Unavailable or ends the session

Rails refreshes the access token just in time, under a lock per session on the session Redis (#249).
If the token endpoint or discovery is unreachable, times out or answers 5xx, or the lock is not
acquired within `TOKEN_REFRESH_LOCK_WAIT_SECONDS`, the request renders the Unavailable page with
HTTP 503 and the session keeps its tokens, so the next request can refresh once Keycloak is back.
If Keycloak rejects the refresh (`invalid_grant`, revoked token, any other 4xx), the session is
deleted in Redis before the lock is released and the request is redirected to login; requests that
waited on the lock find the session gone and are redirected as well. Only the OAuth error code is logged.

A request that did not change the tokens itself writes its session with the tokens stored in Redis, not the
ones it loaded (#303), so a request that started before a parallel refresh cannot restore a rotated refresh
token. The Redis key layout is unchanged. The read and the write run in a `WATCH`/`MULTI` transaction that is
retried when the session key changed in between; if every attempt loses against a concurrent write, the
session is not saved for that request (logged, like a failed write while Redis is unreachable) and the stored
session, including its tokens, stays as it is.
A request that loaded a stored session does not write it back once a parallel logout, a rejected refresh or
the TTL deleted it; the session stays deleted and the request's cookie no longer resolves to a session.

Tested: `src/Web/Rails/test/integration/token_refresh_test.rb`
(`token endpoint timeout returns 503 …`, `unreachable token endpoint …`, `lock timeout …`, `refresh returning invalid_grant …`),
`src/Web/Rails/test/integration/token_refresh_concurrency_test.rb`
(`a request that loaded the session before a parallel refresh …`, `with refresh token reuse detection …`,
`a logout while another request …`, `a rejected refresh while another request …`)
and `src/Web/Rails/test/lib/redis_session_store_test.rb`.

## Hierarchy cycle attempt → rejected with a clear error

`TenantHierarchyService` validates every create/move against the ancestor chain (recursive CTE,
`GetAncestorChainAsync`). A tenant cannot be its own parent, and a move that would place a tenant
inside its own subtree is rejected with `DomainException("tenant.cycle")` before any write. Depth
and parent-type rules are enforced the same way.

Tested: `Tests.Plans.Unit/Tenants/TenantHierarchyServiceTests.cs`
(`DirectCycle_SelfAsParent_Throws`, `IndirectCycle_TenantInAncestorChain_Throws`).

## Related

- Health checks per service expose these degraded states at `/health` (#54).
- See [observability.md](observability.md) for tracing across the same failure paths.
