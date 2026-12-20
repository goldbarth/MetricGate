# Server-side session store backed by Redis.
#
# The browser cookie carries only the public session ID. Session data, including tokens,
# lives in Redis as JSON under "<key_prefix><hashed private session ID>".
# Redis connection errors on read propagate so that controllers can render the
# Unavailable state instead of silently treating the user as logged out.
#
# The OIDC tokens in a session are refreshed by TokenRefresh, which writes them to Redis under its
# lock while other requests of the same session may still be running (#303). A request that did not
# change the tokens therefore writes its session with the tokens currently stored in Redis, not the
# ones it loaded, so it never restores tokens that a parallel refresh replaced. A request that loaded
# a stored session also does not write it back once a parallel logout or a rejected refresh deleted
# it. The read and the write run in a WATCH/MULTI transaction that is retried if the key changed in
# between.
class RedisSessionStore < ActionDispatch::Session::AbstractSecureStore
  # The session key holding the OIDC tokens.
  TOKENS = "oidc_tokens".freeze
  # Request headers set when the session is loaded: whether it was stored in Redis, and its tokens.
  LOADED_STORED = "metricgate.session.loaded_stored".freeze
  LOADED_TOKENS = "metricgate.session.loaded_tokens".freeze
  # Each retry follows a concurrent write of the same session; this bounds the loop.
  WRITE_ATTEMPTS = 5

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

  # Also called again after reset_session, which finds no stored session and resets both headers.
  def find_session(request, sid)
    data = sid && read_session_data(sid)
    request.set_header(LOADED_STORED, !data.nil?)
    # A copy, so an in-place change of the session's tokens still counts as a change.
    request.set_header(LOADED_TOKENS, data&.dig(TOKENS).deep_dup)
    data ? [ sid, data ] : [ generate_sid, {} ]
  end

  # The TTL is a backstop that removes abandoned sessions; SessionTimeouts enforces expiry.
  # A new session (before login, or after reset_session) is written as it is. A session loaded from
  # Redis is written only while it is still stored; a request that set new tokens (its own refresh)
  # writes them, any other request keeps the stored ones.
  def write_session(request, sid, session, _options)
    key = redis_key(sid)
    if request.get_header(LOADED_STORED)
      keep_tokens = session[TOKENS] == request.get_header(LOADED_TOKENS)
      return false unless write_stored_session(key, session, keep_tokens:)
    else
      redis.set(key, JSON.generate(session), ex: @ttl)
    end
    sid
  rescue Redis::BaseConnectionError => error
    Rails.logger.warn("Session store unavailable, session not saved: #{error.class}")
    false
  end

  # Writes the session if it is still stored, with the stored tokens if keep_tokens. A session that a
  # logout or a rejected refresh deleted meanwhile stays deleted; the request's cookie then resolves
  # to no session. Returns false if every attempt lost against a concurrent write.
  def write_stored_session(key, session, keep_tokens:)
    WRITE_ATTEMPTS.times do
      written = redis.watch(key) do
        stored = parse_session(redis.get(key))
        if stored.nil?
          # WATCH stays on the shared connection unless a MULTI or UNWATCH ends it.
          redis.unwatch
          :deleted
        else
          data = keep_tokens && stored.key?(TOKENS) ? session.merge(TOKENS => stored[TOKENS]) : session
          redis.multi { |transaction| transaction.set(key, JSON.generate(data), ex: @ttl) }
        end
      end
      return true if written
    end
    Rails.logger.warn("Session store contended, session not saved after #{WRITE_ATTEMPTS} attempts")
    false
  end

  def delete_session(_request, sid, _options)
    redis.del(redis_key(sid))
    generate_sid
  end

  def read_session_data(sid)
    parse_session(redis.get(redis_key(sid)))
  end

  def parse_session(json)
    json && JSON.parse(json)
  end
end
