# Just-in-time refresh of the OIDC access token (plan Phase 2 "Auth and session", risk
# "Refresh-token race on parallel requests"). See TokenRefresh and SessionLock.
#
# Environment:
#   TOKEN_REFRESH_MARGIN_SECONDS     Refresh when the access token expires within this margin (default 30);
#                                    must stay below the Keycloak access token lifespan
#   TOKEN_REFRESH_TIMEOUT_SECONDS    Open and read timeout of the Keycloak token request (default 2)
#   TOKEN_REFRESH_LOCK_WAIT_SECONDS  How long a request waits for the refresh lock before it renders
#                                    the Unavailable state (default 5)

refresh = Rails.application.config.x.token_refresh
refresh.margin = Integer(ENV.fetch("TOKEN_REFRESH_MARGIN_SECONDS", "30"))
refresh.timeout = Float(ENV.fetch("TOKEN_REFRESH_TIMEOUT_SECONDS", "2"))
refresh.lock_wait = Float(ENV.fetch("TOKEN_REFRESH_LOCK_WAIT_SECONDS", "5"))
# The lock outlives the token request (connect plus read timeout) and the Redis round trips
# (1 s timeouts each), so it does not expire while its holder is still refreshing.
refresh.lock_ttl = 2 * refresh.timeout + 3
