# Server-side session store backed by Redis.
#
# The browser cookie carries only the public session ID. Session data, including tokens,
# lives in Redis as JSON under "<key_prefix><hashed private session ID>".
# Redis connection errors on read propagate so that controllers can render the
# Unavailable state instead of silently treating the user as logged out.
class RedisSessionStore < ActionDispatch::Session::AbstractSecureStore
  # A Redis client for the session database, set by config/initializers/session_store.rb.
  cattr_accessor :redis

  def initialize(app, options = {})
    options = options.dup
    @key_prefix = options.delete(:key_prefix)
    raise ArgumentError, "key_prefix is required" if @key_prefix.blank?

    @ttl = Integer(options.delete(:ttl))
    super
  end

  # The Redis key of a session; also used by TokenRefresh to update the stored tokens under its lock.
  def self.redis_key(key_prefix, sid)
    "#{key_prefix}#{sid.private_id}"
  end

  def redis_key(sid)
    self.class.redis_key(@key_prefix, sid)
  end

  private

  def find_session(_request, sid)
    data = sid && read_session_data(sid)
    data ? [ sid, data ] : [ generate_sid, {} ]
  end

  # The TTL is a backstop that removes abandoned sessions; SessionTimeouts enforces expiry.
  def write_session(_request, sid, session, _options)
    redis.set(redis_key(sid), JSON.generate(session), ex: @ttl)
    sid
  rescue Redis::BaseConnectionError => error
    Rails.logger.warn("Session store unavailable, session not saved: #{error.class}")
    false
  end

  def delete_session(_request, sid, _options)
    redis.del(redis_key(sid))
    generate_sid
  end

  def read_session_data(sid)
    json = redis.get(redis_key(sid))
    json && JSON.parse(json)
  end
end
