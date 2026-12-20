require "test_helper"

# OIDC login against a WebMock-stubbed Keycloak (#248): request phase, server-side code exchange,
# session rotation and callback failures, with the real OmniAuth middleware and session store.
class OidcLoginTest < ActionDispatch::IntegrationTest
  include OidcProviderStub
  include PlansStub

  COOKIE = "_metricgate_session".freeze
  CODE = "authorization-code-#{SecureRandom.hex(8)}".freeze

  setup do
    @original_redis = RedisSessionStore.redis
    @redis = FakeSessionRedis.new
    RedisSessionStore.redis = @redis
    https!
    stub_oidc_discovery
    # The root page reads the logged-in user's subtree (#254).
    stub_plans_subtree(TENANT_ID)
  end

  teardown do
    RedisSessionStore.redis = @original_redis
  end

  test "login POST redirects to the authorization endpoint with PKCE S256, state and nonce" do
    post "/auth/openid_connect"

    assert_response :redirect
    location = URI(response.location)
    assert_equal AUTHORIZATION_ENDPOINT, "#{location.scheme}://#{location.host}:#{location.port}#{location.path}"

    query = Rack::Utils.parse_query(location.query)
    assert_equal "S256", query["code_challenge_method"]
    assert_match(/\A[A-Za-z0-9_-]{43}\z/, query["code_challenge"])
    assert query["state"].present?, "authorization request carries no state"
    assert query["nonce"].present?, "authorization request carries no nonce"
    assert_equal "code", query["response_type"]
    assert_equal CLIENT_ID, query["client_id"]
    assert_equal "https://localhost:7004/auth/openid_connect/callback", query["redirect_uri"]
    assert_includes query["scope"].split, "openid"
  end

  test "GET on the login request path does not start the flow" do
    get "/auth/openid_connect"

    assert_response :not_found
    refute response.redirect?
    assert_not_requested :get, "#{ISSUER}/.well-known/openid-configuration"
    assert @redis.data.values.none? { |json| json.include?("omniauth.state") }
  end

  test "login POST without a CSRF token does not start the flow" do
    with_forgery_protection do
      post "/auth/openid_connect"

      assert_response :unauthorized
      assert_includes response.body, "The sign-in request could not be verified."

      get login_path
      token = response.body[/name="authenticity_token" value="([^"]+)"/, 1]
      assert token, "login page has no CSRF token"

      post "/auth/openid_connect", params: { authenticity_token: token }
      assert_response :redirect
      assert response.location.start_with?(AUTHORIZATION_ENDPOINT)
    end
  end

  test "valid callback exchanges the code server-side, stores tokens only in the session and rotates the session ID" do
    location = start_login
    pre_login_id = cookies[COOKIE]
    pre_login_key = session_key(pre_login_id)
    assert @redis.data.key?(pre_login_key), "request phase stored no pre-login session"

    tokens = stub_oidc_token_exchange(nonce: location.fetch("nonce"))
    get "/auth/openid_connect/callback", params: { code: CODE, state: location.fetch("state") }

    assert_redirected_to root_path
    assert_requested(:post, TOKEN_ENDPOINT) do |request|
      body = Rack::Utils.parse_query(request.body)
      challenge = Base64.urlsafe_encode64(Digest::SHA256.digest(body.fetch("code_verifier")), padding: false)
      body["grant_type"] == "authorization_code" && body["code"] == CODE &&
        challenge == location.fetch("code_challenge")
    end

    # Session ID rotated; the pre-login ID is gone from Redis.
    post_login_id = cookies[COOKIE]
    refute_equal pre_login_id, post_login_id
    refute @redis.data.key?(pre_login_key), "pre-login session still resolves"

    stored = JSON.parse(@redis.data.fetch(session_key(post_login_id)))
    assert_equal({ "id" => SUBJECT, "roles" => %w[reseller-admin], "tenant_id" => TENANT_ID }, stored.fetch("user"))
    assert_equal tokens[:access_token], stored.dig("oidc_tokens", "access_token")
    assert_equal tokens[:refresh_token], stored.dig("oidc_tokens", "refresh_token")
    assert_equal tokens[:id_token], stored.dig("oidc_tokens", "id_token")
    assert_kind_of Integer, stored.dig("oidc_tokens", "expires_at")
    refute stored.key?("omniauth.state")
    refute stored.key?("omniauth.pkce.verifier")

    # Tokens are not in the cookie or the response.
    assert_no_token_in_response(tokens)
    refute_includes CGI.unescape(session_set_cookie), tokens[:access_token]

    # The new ID resolves to the logged-in user; the old one does not.
    get root_path
    assert_response :ok
    assert_includes response.body, SUBJECT
    assert_includes response.body, "reseller-admin"
    assert_no_token_in_response(tokens)

    cookies[COOKIE] = pre_login_id
    get root_path
    assert_redirected_to login_path
  end

  test "no page renders a token value" do
    tokens = log_in

    [ root_path, login_path ].each do |path|
      get path
      assert_response :ok
      assert_no_token_in_response(tokens)
    end
  end

  test "callback with a mismatching state renders the error page and creates no authenticated session" do
    location = start_login
    stub_oidc_token_exchange(nonce: location.fetch("nonce"))

    get "/auth/openid_connect/callback", params: { code: CODE, state: "forged-#{location.fetch("state")}" }

    assert_failure_page
    assert_not_requested :post, TOKEN_ENDPOINT
    assert_no_authenticated_session
    get root_path
    assert_redirected_to login_path
  end

  test "Keycloak error on the callback renders the error page" do
    location = start_login

    get "/auth/openid_connect/callback", params: { error: "access_denied", state: location.fetch("state") }

    assert_failure_page
    assert_includes response.body, "Sign-in was cancelled."
    assert_no_authenticated_session
  end

  test "rejected code exchange renders the error page" do
    location = start_login
    stub_request(:post, TOKEN_ENDPOINT).to_return(json_response({ error: "invalid_grant" }, status: 400))

    get "/auth/openid_connect/callback", params: { code: CODE, state: location.fetch("state") }

    assert_failure_page
    assert_no_authenticated_session
  end

  test "unreachable token endpoint renders the error page" do
    location = start_login
    stub_request(:post, TOKEN_ENDPOINT).to_raise(Errno::ECONNREFUSED)

    get "/auth/openid_connect/callback", params: { code: CODE, state: location.fetch("state") }

    assert_failure_page
    assert_no_authenticated_session
  end

  test "tokens signed with a foreign key render the error page" do
    location = start_login
    stub_oidc_token_exchange(nonce: location.fetch("nonce"), signing_key: OpenSSL::PKey::RSA.generate(2048))

    get "/auth/openid_connect/callback", params: { code: CODE, state: location.fetch("state") }

    assert_failure_page
    assert_no_authenticated_session
  end

  test "unauthenticated access to a protected page redirects to login" do
    get root_path

    assert_redirected_to login_path
    assert_response :see_other
  end

  test "login page offers a POST form to the request phase" do
    get login_path

    assert_response :ok
    assert_select "form[action='/auth/openid_connect'][method='post'][data-turbo='false']"
  end

  private

  # Runs the request phase and returns the authorization request's query parameters.
  def start_login
    post "/auth/openid_connect"
    assert_response :redirect
    Rack::Utils.parse_query(URI(response.location).query)
  end

  def log_in
    location = start_login
    tokens = stub_oidc_token_exchange(nonce: location.fetch("nonce"))
    get "/auth/openid_connect/callback", params: { code: CODE, state: location.fetch("state") }
    assert_redirected_to root_path
    tokens
  end

  def assert_failure_page
    assert_response :unauthorized
    assert_includes response.body, "Sign-in failed"
    assert_select "a[href='#{login_path}']", text: "Try again"
    refute_match(/omniauth|\.rb:\d+|Traceback|backtrace/i, response.body)
  end

  def assert_no_authenticated_session
    @redis.data.each_value do |json|
      stored = JSON.parse(json)
      refute stored.key?(Authentication::USER), "an authenticated session was created"
      refute stored.key?(Authentication::TOKENS), "tokens were stored"
    end
  end

  def assert_no_token_in_response(tokens)
    tokens.each_value do |value|
      refute_includes response.body, value
      Array(response.headers["set-cookie"]).each { |header| refute_includes CGI.unescape(header), value }
    end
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
