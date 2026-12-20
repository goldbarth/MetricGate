# Just-in-time refresh of the OIDC tokens held in a Redis session (#249).
#
# The access token is refreshed when it has expired or expires within the configured margin.
# Keycloak rotates refresh tokens, so two parallel refreshes with the same refresh token would end
# the session. The refresh therefore runs under a SessionLock on the session Redis, and inside the
# lock the tokens are read again from Redis: a request that waited on the lock uses the tokens the
# refreshing request stored instead of refreshing again.
#
# Outcomes:
# - fresh tokens are returned (unchanged, adopted from another request, or refreshed and stored);
# - SessionEnded: Keycloak rejected the refresh (invalid_grant, revoked token, other 4xx) or the
#   session is gone; the session is deleted in Redis before the lock is released;
# - Unavailable: Keycloak unreachable, timed out or answered 5xx, or the lock timed out; the
#   session is kept.
class TokenRefresh
  class SessionEnded < StandardError; end
  class Unavailable < StandardError; end
  class Rejected < StandardError; end
  private_constant :Rejected

  TOKENS = RedisSessionStore::TOKENS
  LOCK_SUFFIX = ":token-refresh-lock".freeze

  def self.call(tokens, session_key:, redis: RedisSessionStore.redis,
                settings: Rails.configuration.x.token_refresh, oidc_config: Rails.configuration.x.oidc)
    new(session_key: session_key, redis: redis, settings: settings, oidc_config: oidc_config).call(tokens)
  end

  def initialize(session_key:, redis:, settings:, oidc_config:)
    @session_key = session_key
    @redis = redis
    @settings = settings
    @oidc_config = oidc_config
  end

  # Returns tokens that are valid for at least the margin.
  def call(tokens)
    return tokens if fresh?(tokens)

    # Discovery runs before the lock, so the lock only covers Redis and the bounded token request.
    endpoint = token_endpoint
    lock.synchronize { refresh_once(endpoint) }
  rescue SessionLock::Timeout
    raise Unavailable, "token refresh lock timed out"
  end

  private

  def refresh_once(endpoint)
    stored = read_session
    raise SessionEnded, "session no longer exists" if stored.nil?

    current = stored[TOKENS]
    return current if fresh?(current)

    refreshed = request_tokens(endpoint, current)
    stored[TOKENS] = refreshed
    @redis.set(@session_key, JSON.generate(stored), keepttl: true)
    refreshed
  rescue Rejected => error
    Rails.logger.warn("Token refresh rejected, session ended: #{error.message}")
    @redis.del(@session_key)
    raise SessionEnded, "token refresh rejected"
  end

  def fresh?(tokens)
    tokens.is_a?(Hash) && tokens["access_token"].present? && tokens["expires_at"].is_a?(Integer) &&
      tokens["expires_at"] - @settings.margin > Time.current.to_i
  end

  def read_session
    json = @redis.get(@session_key)
    json && JSON.parse(json)
  end

  def request_tokens(endpoint, tokens)
    refresh_token = tokens.is_a?(Hash) ? tokens["refresh_token"] : nil
    raise Rejected, "no refresh token" if refresh_token.blank?

    response = connection.post(endpoint) do |request|
      request.body = { grant_type: "refresh_token", refresh_token: refresh_token }
      request.body[:client_id] = @oidc_config.client_id if @oidc_config.client_secret.nil?
    end
    tokens_from(response, tokens)
  rescue Faraday::Error => error
    raise Unavailable, "token endpoint unreachable: #{error.class}"
  end

  def tokens_from(response, previous)
    raise Unavailable, "token endpoint answered #{response.status}" if response.status >= 500

    body = parse_json(response.body)
    raise Rejected, "#{response.status} #{error_code(body)}" unless response.success?
    raise Rejected, "no access token in the response" if body["access_token"].blank?

    {
      "access_token" => body["access_token"],
      # Keycloak rotates the refresh token; keep the previous one only if none was issued.
      "refresh_token" => body["refresh_token"].presence || previous["refresh_token"],
      "id_token" => body["id_token"].presence || previous["id_token"],
      "expires_at" => (Time.current.to_i + body["expires_in"].to_i if body["expires_in"])
    }
  end

  def parse_json(body)
    parsed = JSON.parse(body.to_s)
    parsed.is_a?(Hash) ? parsed : {}
  rescue JSON::ParserError
    {}
  end

  # Only the OAuth error code is logged, restricted to its RFC 6749 character set.
  def error_code(body)
    body["error"].to_s[/\A[\x20-\x21\x23-\x5B\x5D-\x7E]{1,64}/].inspect
  end

  def token_endpoint
    OpenIDConnect::Discovery::Provider::Config.discover!(@oidc_config.issuer).token_endpoint
  rescue OpenIDConnect::Discovery::DiscoveryFailed => error
    raise Unavailable, "OIDC discovery failed: #{error.class}"
  end

  def lock
    SessionLock.new(@redis, "#{@session_key}#{LOCK_SUFFIX}", ttl: @settings.lock_ttl, wait: @settings.lock_wait)
  end

  # Client authentication as in the login code exchange: HTTP Basic with form-encoded credentials.
  def connection
    Faraday.new do |f|
      f.options.open_timeout = @settings.timeout
      f.options.read_timeout = @settings.timeout
      f.request :url_encoded
      if @oidc_config.client_secret
        f.request :authorization, :basic,
          URI.encode_www_form_component(@oidc_config.client_id), URI.encode_www_form_component(@oidc_config.client_secret)
      end
      f.adapter Faraday.default_adapter
    end
  end
end
