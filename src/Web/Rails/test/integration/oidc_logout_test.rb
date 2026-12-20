require "test_helper"

# Logout against a WebMock-stubbed Keycloak (#250): refresh token revocation, session deletion and
# RP-initiated logout, with the real OmniAuth login, session store and CSRF protection.
class OidcLogoutTest < ActionDispatch::IntegrationTest
  include OidcProviderStub
  include PlansStub

  COOKIE = "_metricgate_session".freeze
  CODE = "authorization-code-#{SecureRandom.hex(8)}".freeze
  CLIENT_SECRET = "test-client-secret-#{SecureRandom.hex(8)}".freeze
  POST_LOGOUT_REDIRECT_URI = "https://localhost:7004/".freeze

  setup do
    @original_redis = RedisSessionStore.redis
    @redis = FakeSessionRedis.new
    RedisSessionStore.redis = @redis
    @original_client_secret = Rails.configuration.x.oidc.client_secret
    Rails.configuration.x.oidc.client_secret = CLIENT_SECRET
    @log = StringIO.new
    @log_capture = ActiveSupport::Logger.new(@log)
    Rails.logger.broadcast_to(@log_capture)
    https!
    stub_oidc_discovery
    # The root page reads the logged-in user's subtree (#254).
    stub_plans_subtree(TENANT_ID)
  end

  teardown do
    Rails.logger.stop_broadcasting_to(@log_capture)
    Rails.configuration.x.oidc.client_secret = @original_client_secret
    RedisSessionStore.redis = @original_redis
  end

  test "logout revokes the stored refresh token once at the revocation endpoint" do
    tokens = log_in
    stub_request(:post, REVOCATION_ENDPOINT).to_return(status: 200)

    delete logout_path

    assert_requested(:post, REVOCATION_ENDPOINT, times: 1) do |request|
      form = Rack::Utils.parse_query(request.body)
      form == {
        "token" => tokens[:refresh_token],
        "token_type_hint" => "refresh_token",
        "client_id" => CLIENT_ID,
        "client_secret" => CLIENT_SECRET
      } && request.headers["Content-Type"] == "application/x-www-form-urlencoded"
    end
  end

  test "logout deletes the session, clears the cookie and redirects to the end-session endpoint" do
    tokens = log_in
    session_id = cookies[COOKIE]
    key = session_key(session_id)
    assert_equal tokens[:id_token], JSON.parse(@redis.data.fetch(key)).dig("oidc_tokens", "id_token")
    stub_request(:post, REVOCATION_ENDPOINT).to_return(status: 200)

    delete logout_path

    assert_end_session_redirect(id_token: tokens[:id_token])
    assert_no_token_in_response(tokens)
    assert_no_token_in_log(tokens)
    assert_session_ended(key)

    # The old session ID does not resolve to a user any more.
    cookies[COOKIE] = session_id
    get root_path
    assert_redirected_to login_path
  end

  test "revocation endpoint returning 500 still deletes the session and redirects" do
    tokens = log_in
    key = session_key(cookies[COOKIE])
    stub_request(:post, REVOCATION_ENDPOINT).to_return(status: 500, body: "boom")

    delete logout_path

    assert_requested :post, REVOCATION_ENDPOINT, times: 1
    assert_end_session_redirect(id_token: tokens[:id_token])
    assert_session_ended(key)
    assert_includes @log.string, "OIDC logout: refresh token revocation failed: HTTP 500"
    assert_no_token_in_log(tokens)
  end

  test "unreachable revocation endpoint still deletes the session and redirects" do
    tokens = log_in
    key = session_key(cookies[COOKIE])
    stub_request(:post, REVOCATION_ENDPOINT).to_raise(Errno::ECONNREFUSED)

    delete logout_path

    assert_end_session_redirect(id_token: tokens[:id_token])
    assert_session_ended(key)
    assert_includes @log.string, "OIDC logout: refresh token revocation failed: Faraday::ConnectionFailed"
    assert_no_token_in_log(tokens)
  end

  test "unavailable discovery still deletes the session and redirects to the post-logout URI" do
    tokens = log_in
    key = session_key(cookies[COOKIE])
    stub_request(:get, "#{ISSUER}/.well-known/openid-configuration").to_raise(Errno::ECONNREFUSED)

    delete logout_path

    assert_redirected_to POST_LOGOUT_REDIRECT_URI
    assert_response :see_other
    assert_not_requested :post, REVOCATION_ENDPOINT
    assert_session_ended(key)
    assert_includes @log.string, "OIDC logout: discovery failed"
    assert_no_token_in_log(tokens)
  end

  test "GET on the logout path does not log out" do
    log_in
    key = session_key(cookies[COOKIE])

    get "/logout"

    assert_response :not_found
    assert_not_requested :post, REVOCATION_ENDPOINT
    assert @redis.data.key?(key), "session was deleted"
    get root_path
    assert_response :ok
  end

  test "logout without a CSRF token does not log out" do
    log_in
    key = session_key(cookies[COOKIE])

    with_forgery_protection do
      delete logout_path

      assert_response :unprocessable_content
      assert_not_requested :post, REVOCATION_ENDPOINT
      assert @redis.data.key?(key), "session was deleted"

      get root_path
      assert_response :ok
      token = response.body[/name="authenticity_token" value="([^"]+)"/, 1]
      assert token, "logout form has no CSRF token"
      stub_request(:post, REVOCATION_ENDPOINT).to_return(status: 200)

      delete logout_path, params: { authenticity_token: token }
      assert_response :see_other
      assert_session_ended(key)
    end
  end

  test "logout without a logged-in user redirects to login without calling Keycloak" do
    delete logout_path

    assert_redirected_to login_path
    assert_response :see_other
    assert_not_requested :post, REVOCATION_ENDPOINT
    assert_not_requested :get, "#{ISSUER}/.well-known/openid-configuration"
  end

  test "home page offers a DELETE logout form without Turbo" do
    log_in

    get root_path

    assert_select "form[action='#{logout_path}'][method='post'][data-turbo='false']" do
      assert_select "input[name='_method'][value='delete']", count: 1
    end
  end

  private

  def log_in
    post "/auth/openid_connect"
    assert_response :redirect
    location = Rack::Utils.parse_query(URI(response.location).query)
    tokens = stub_oidc_token_exchange(nonce: location.fetch("nonce"))
    get "/auth/openid_connect/callback", params: { code: CODE, state: location.fetch("state") }
    assert_redirected_to root_path
    tokens
  end

  def assert_end_session_redirect(id_token:)
    assert_response :see_other
    location = URI(response.location)
    assert_equal END_SESSION_ENDPOINT, "#{location.scheme}://#{location.host}:#{location.port}#{location.path}"
    query = Rack::Utils.parse_query(location.query)
    assert_equal id_token, query["id_token_hint"]
    assert_equal POST_LOGOUT_REDIRECT_URI, query["post_logout_redirect_uri"]
  end

  # The Redis key is gone, no other session holds a user or tokens and the cookie is expired.
  # Ends with a request to a protected page, so it replaces the current response.
  def assert_session_ended(key)
    refute @redis.data.key?(key), "session key still exists"
    @redis.data.each_value do |json|
      stored = JSON.parse(json)
      refute stored.key?(Authentication::USER), "a session still holds a user"
      refute stored.key?(Authentication::TOKENS), "a session still holds tokens"
    end

    cookie = session_set_cookie
    assert_match(/\A#{COOKIE}=;/o, cookie)
    assert_match(/max-age=0|expires=Thu, 01 Jan 1970/i, cookie)
    assert cookies[COOKIE].blank?, "session cookie still set"

    get root_path
    assert_redirected_to login_path
  end

  def assert_no_token_in_response(tokens)
    tokens.except(:id_token).each_value do |value|
      refute_includes response.location.to_s, value
    end
    tokens.each_value do |value|
      refute_includes response.body, value
      Array(response.headers["set-cookie"]).each { |header| refute_includes CGI.unescape(header), value }
    end
  end

  def assert_no_token_in_log(tokens)
    tokens.each_value { |value| refute_includes @log.string, value }
    refute_includes @log.string, CLIENT_SECRET
  end

  def session_key(public_id)
    sid = Rack::Session::SessionId.new(public_id)
    "#{Rails.application.config.session_options.fetch(:key_prefix)}#{sid.private_id}"
  end

  def session_set_cookie
    Array(response.headers["set-cookie"]).flat_map { |header| header.split("\n") }
      .find { |header| header.start_with?("#{COOKIE}=") }.to_s
  end

  def with_forgery_protection
    original = ActionController::Base.allow_forgery_protection
    ActionController::Base.allow_forgery_protection = true
    yield
  ensure
    ActionController::Base.allow_forgery_protection = original
  end
end
