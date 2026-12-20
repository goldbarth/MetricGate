require "test_helper"

# Just-in-time token refresh (#249) against a WebMock-stubbed Keycloak, with the real OmniAuth
# login, session store (in-memory Redis fake) and Authentication concern.
class TokenRefreshTest < ActionDispatch::IntegrationTest
  include TokenRefreshHelpers

  setup do
    @original_redis = RedisSessionStore.redis
    @redis = FakeSessionRedis.new
    RedisSessionStore.redis = @redis
    https!
    stub_oidc_discovery
    # The root page reads the logged-in user's subtree (#254).
    stub_plans_subtree(TENANT_ID)
    @login_tokens = log_in_via_oidc
    @key = session_redis_key
  end

  teardown do
    RedisSessionStore.redis = @original_redis
  end

  test "expired access token triggers exactly one refresh call and the request succeeds" do
    refresh, rotated = stub_refresh_success
    expire_access_token

    get root_path

    assert_response :ok
    assert_includes response.body, SUBJECT
    assert_requested refresh, times: 1
    assert_requested(:post, TOKEN_ENDPOINT, times: 1) do |request|
      body = Rack::Utils.parse_query(request.body)
      body == { "grant_type" => "refresh_token", "refresh_token" => @login_tokens[:refresh_token], "client_id" => CLIENT_ID }
    end

    stored = stored_tokens(@redis, @key)
    assert_equal rotated[:access_token], stored.fetch("access_token")
    assert_equal rotated[:refresh_token], stored.fetch("refresh_token")
    assert_equal rotated[:id_token], stored.fetch("id_token")
    assert_equal Time.current.to_i + 300, stored.fetch("expires_at")
    rotated.each_value { |value| refute_includes response.body, value }

    get root_path
    assert_response :ok
    assert_requested refresh, times: 1
  end

  test "valid access token outside the margin is not refreshed" do
    refresh = stub_refresh
    travel 200.seconds # 100 s left, margin 30 s

    get root_path

    assert_response :ok
    assert_not_requested refresh
    assert_equal @login_tokens[:access_token], stored_tokens(@redis, @key).fetch("access_token")
  end

  test "access token expiring within the margin is refreshed" do
    refresh, rotated = stub_refresh_success
    travel 280.seconds # 20 s left, margin 30 s

    get root_path

    assert_response :ok
    assert_requested refresh, times: 1
    assert_equal rotated[:access_token], stored_tokens(@redis, @key).fetch("access_token")
  end

  test "refresh returning invalid_grant deletes the session and redirects to login" do
    refresh = stub_refresh.to_return(json_response({ error: "invalid_grant", error_description: "Token is not active" }, status: 400))
    expire_access_token

    get root_path

    assert_redirected_to login_path
    assert_response :see_other
    assert_requested refresh, times: 1
    refute @redis.data.key?(@key), "session still exists in Redis"
    assert_no_tokens_stored

    get root_path
    assert_redirected_to login_path
    assert_requested refresh, times: 1
  end

  test "revoked refresh token (401 from Keycloak) ends the session" do
    stub_refresh.to_return(json_response({ error: "unauthorized_client" }, status: 401))
    expire_access_token

    get root_path

    assert_redirected_to login_path
    refute @redis.data.key?(@key)
  end

  test "Turbo frame request with failed refresh triggers a full-page navigation to login" do
    stub_refresh.to_return(json_response({ error: "invalid_grant" }, status: 400))
    expire_access_token
    frame = { "Turbo-Frame" => "tenant-nav", "Accept" => "text/html, application/xhtml+xml" }

    get root_path, headers: frame

    assert_redirected_to login_path
    assert_response :see_other
    refute @redis.data.key?(@key)

    # Turbo follows the redirect inside the frame (fetch keeps the Turbo-Frame header). The login page
    # then tells Turbo to leave the frame and load the whole page.
    follow_redirect!(headers: frame)
    assert_response :ok
    assert_select "meta[name='turbo-visit-control'][content='reload']"
  end

  test "Turbo stream request with failed refresh redirects to login, which Turbo follows as a page visit" do
    stub_refresh.to_return(json_response({ error: "invalid_grant" }, status: 400))
    expire_access_token

    get root_path, headers: { "Accept" => "text/vnd.turbo-stream.html, text/html, application/xhtml+xml" }

    assert_redirected_to login_path
    assert_response :see_other
    refute @redis.data.key?(@key)
  end

  test "login page outside a Turbo frame does not force a reload" do
    get login_path

    assert_response :ok
    assert_select "meta[name='turbo-visit-control']", count: 0
  end

  test "token endpoint timeout returns 503 and keeps the session" do
    stub_refresh.to_timeout
    expire_access_token

    get root_path

    assert_unavailable_and_session_kept

    # Keycloak is back: the kept session refreshes and continues.
    refresh, rotated = stub_refresh_success
    get root_path
    assert_response :ok
    # WebMock counts by request pattern: the timed-out attempt plus this one.
    assert_requested refresh, times: 2
    assert_equal rotated[:refresh_token], stored_tokens(@redis, @key).fetch("refresh_token")
  end

  test "unreachable token endpoint returns 503 and keeps the session" do
    stub_refresh.to_raise(Errno::ECONNREFUSED)
    expire_access_token

    get root_path

    assert_unavailable_and_session_kept
  end

  test "token endpoint server error returns 503 and keeps the session" do
    stub_refresh.to_return(status: 502, body: "Bad Gateway")
    expire_access_token

    get root_path

    assert_unavailable_and_session_kept
  end

  test "unreachable discovery returns 503 and keeps the session" do
    stub_request(:get, "#{ISSUER}/.well-known/openid-configuration").to_raise(Errno::ECONNREFUSED)
    refresh = stub_refresh
    expire_access_token

    get root_path

    assert_unavailable_and_session_kept
    assert_not_requested refresh
  end

  test "lock timeout returns 503 and keeps the session" do
    @redis.set("#{@key}#{TokenRefresh::LOCK_SUFFIX}", "held-by-another-request", px: 60_000)
    refresh = stub_refresh
    expire_access_token

    with_token_refresh_settings(lock_wait: 0.2) { get root_path }

    assert_unavailable_and_session_kept
    assert_not_requested refresh
  end

  test "request that waited on the lock uses the tokens stored by the refreshing request" do
    refresh = stub_refresh
    expire_access_token
    lock_key = "#{@key}#{TokenRefresh::LOCK_SUFFIX}"
    adopted = { "access_token" => "adopted-access", "refresh_token" => "adopted-refresh", "id_token" => "adopted-id",
                "expires_at" => Time.current.to_i + 300 }

    # Another request holds the lock, then stores refreshed tokens and releases it.
    @redis.set(lock_key, "other", px: 60_000)
    other = Thread.new do
      sleep 0.2
      stored = JSON.parse(@redis.get(@key))
      @redis.set(@key, JSON.generate(stored.merge(Authentication::TOKENS => adopted)), keepttl: true)
      @redis.del(lock_key)
    end

    get root_path
    other.join

    assert_response :ok
    assert_not_requested refresh
    assert_equal adopted, stored_tokens(@redis, @key)
  end

  test "session without a refresh token ends without calling Keycloak" do
    stored = JSON.parse(@redis.get(@key))
    stored[Authentication::TOKENS].delete("refresh_token")
    @redis.set(@key, JSON.generate(stored), keepttl: true)
    refresh = stub_refresh
    expire_access_token

    get root_path

    assert_redirected_to login_path
    assert_not_requested refresh
    refute @redis.data.key?(@key)
  end

  test "refresh keeps the idle-timeout TTL of the session" do
    stub_refresh_success
    expire_access_token

    get root_path

    assert_response :ok
    assert_equal 30.minutes.to_i, @redis.ttls.fetch(@key)
    refute @redis.data.key?("#{@key}#{TokenRefresh::LOCK_SUFFIX}"), "lock was not released"
  end

  private

  def assert_unavailable_and_session_kept
    assert_response :service_unavailable
    assert_includes response.body, "temporarily unavailable"
    assert @redis.data.key?(@key), "session was deleted"
    tokens = stored_tokens(@redis, @key)
    assert_equal @login_tokens[:access_token], tokens.fetch("access_token")
    assert_equal @login_tokens[:refresh_token], tokens.fetch("refresh_token")
    @login_tokens.each_value { |value| refute_includes response.body, value }
  end

  def assert_no_tokens_stored
    @redis.data.each_value do |json|
      refute_includes json, @login_tokens[:refresh_token]
    end
  end

  def with_token_refresh_settings(**overrides)
    settings = Rails.configuration.x.token_refresh
    original = overrides.keys.index_with { |name| settings.public_send(name) }
    overrides.each { |name, value| settings.public_send("#{name}=", value) }
    yield
  ensure
    original&.each { |name, value| settings.public_send("#{name}=", value) }
  end
end
