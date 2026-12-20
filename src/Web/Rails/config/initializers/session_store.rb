# Server-side sessions in Redis (plan: "Stack" and Phase 2 "Auth and session").
# The cookie holds only the session ID; tokens never leave Redis. CookieStore is not used.
#
# Environment:
#   REDIS_URL                       Redis instance shared with Enforcement (default redis://localhost:6379)
#   SESSION_REDIS_DB                Redis DB index for sessions, must not be 0 (default 1)
#   SESSION_KEY_PREFIX              Key prefix for session entries (default metricgate-web:session:)
#   SESSION_IDLE_TIMEOUT_MINUTES    Idle timeout (default 30, decision 7)
#   SESSION_ABSOLUTE_TIMEOUT_HOURS  Absolute timeout since login (default 8, decision 7)

session_db = Integer(ENV.fetch("SESSION_REDIS_DB", "1"))
if session_db.zero?
  raise ArgumentError, "SESSION_REDIS_DB must not be 0: DB 0 holds the Enforcement data"
end

Rails.application.config.x.session_timeouts.idle =
  Integer(ENV.fetch("SESSION_IDLE_TIMEOUT_MINUTES", "30")).minutes
Rails.application.config.x.session_timeouts.absolute =
  Integer(ENV.fetch("SESSION_ABSOLUTE_TIMEOUT_HOURS", "8")).hours

# Short timeouts and no reconnect attempts: a Redis outage surfaces quickly as the Unavailable state.
RedisSessionStore.redis = Redis.new(
  url: ENV.fetch("REDIS_URL", "redis://localhost:6379"),
  db: session_db,
  connect_timeout: 1,
  read_timeout: 1,
  write_timeout: 1,
  reconnect_attempts: 0
)

Rails.application.config.session_store RedisSessionStore,
  key: "_metricgate_session",
  key_prefix: ENV.fetch("SESSION_KEY_PREFIX", "metricgate-web:session:"),
  ttl: Rails.application.config.x.session_timeouts.idle.to_i,
  secure: true,
  # Rack sends a Secure cookie only over HTTPS. System tests run Puma on http://127.0.0.1, which
  # Chrome treats as a secure context, so the test environment sends the cookie there as well.
  assume_ssl: Rails.env.test?,
  httponly: true,
  same_site: :lax
