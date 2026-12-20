# Logs in through the real OIDC flow against the WebMock-stubbed Keycloak (OidcProviderStub) and
# stubs the refresh-token grant on the token endpoint. Used by the token refresh tests (#249).
module TokenRefreshHelpers
  include OidcProviderStub
  include PlansStub

  SESSION_COOKIE = "_metricgate_session".freeze
  LOGIN_CODE = "authorization-code-refresh-test".freeze
  ACCESS_TOKEN_LIFETIME = 300 # expires_in issued by stub_oidc_token_exchange

  # Logs in and returns the tokens issued at login.
  def log_in_via_oidc(session = self)
    session.post "/auth/openid_connect"
    location = Rack::Utils.parse_query(URI(session.response.location).query)
    tokens = stub_oidc_token_exchange(nonce: location.fetch("nonce"))
    session.get "/auth/openid_connect/callback", params: { code: LOGIN_CODE, state: location.fetch("state") }
    session.assert_redirected_to "/"
    tokens
  end

  # Stubs a successful refresh that rotates the refresh token. Pass delay: to keep the request open.
  def stub_refresh_success(delay: 0)
    rotated = {
      access_token: sign_jwt({ iss: ISSUER, sub: SUBJECT, azp: CLIENT_ID, exp: Time.current.to_i + 900, jti: SecureRandom.hex(8) }),
      refresh_token: "refresh-rotated-#{SecureRandom.hex(16)}",
      id_token: "id-token-rotated-#{SecureRandom.hex(16)}"
    }
    stub = stub_refresh.to_return do
      sleep delay if delay.positive?
      json_response(rotated.merge(token_type: "Bearer", expires_in: 300, refresh_expires_in: 1800))
    end
    [ stub, rotated ]
  end

  # The refresh-token grant only, so it does not match the login code exchange.
  def stub_refresh
    stub_request(:post, TOKEN_ENDPOINT).with(body: hash_including("grant_type" => "refresh_token"))
  end

  def session_redis_key(public_id = cookies[SESSION_COOKIE])
    RedisSessionStore.redis_key(
      Rails.application.config.session_options.fetch(:key_prefix), Rack::Session::SessionId.new(public_id)
    )
  end

  def stored_tokens(redis, key = session_redis_key)
    json = redis.get(key)
    json && JSON.parse(json).fetch(Authentication::TOKENS)
  end

  # Past the access token's expiry; well within the 30 min idle timeout.
  def expire_access_token
    travel ACCESS_TOKEN_LIFETIME.seconds + 1
  end
end
