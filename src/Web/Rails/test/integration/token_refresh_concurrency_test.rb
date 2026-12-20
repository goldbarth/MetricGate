require "test_helper"

# Parallel requests of one session with an expired access token (#249, plan risk "Refresh-token
# race on parallel requests"). Each thread runs its own integration session with the same session
# cookie through the full Rails stack; the token endpoint answers slowly so the requests overlap.
# A request that loaded the session before a parallel refresh must not restore the old tokens when
# it commits its session (#303).
#
# Runs against the in-memory Redis fake by default and against a real Redis with:
#   RAILS_LIVE_REDIS=1 REDIS_URL=redis://localhost:$REDIS_PORT bin/rails test test/integration/token_refresh_concurrency_test.rb
class TokenRefreshConcurrencyTest < ActionDispatch::IntegrationTest
  include TokenRefreshHelpers

  PARALLEL_REQUESTS = 8
  REFRESH_DELAY = 0.3

  setup do
    @live = ENV["RAILS_LIVE_REDIS"] == "1"
    @original_redis = RedisSessionStore.redis
    @redis = @live ? @original_redis : FakeSessionRedis.new
    RedisSessionStore.redis = @redis
    https!
    stub_oidc_discovery
    # The root page reads the logged-in user's subtree (#254).
    stub_plans_subtree(TENANT_ID)
    @login_tokens = log_in_via_oidc
    @key = session_redis_key
  end

  teardown do
    @redis.del(@key, "#{@key}#{TokenRefresh::LOCK_SUFFIX}") if @live && @key
    RedisSessionStore.redis = @original_redis
  end

  test "parallel requests with an expired token cause exactly one call to the token endpoint" do
    refresh, rotated = stub_refresh_success(delay: REFRESH_DELAY)
    expire_access_token

    statuses = run_in_parallel(PARALLEL_REQUESTS) { |session| session.get root_path }

    assert_equal [ 200 ] * PARALLEL_REQUESTS, statuses
    assert_requested refresh, times: 1
    assert_equal rotated[:refresh_token], stored_tokens(@redis, @key).fetch("refresh_token")
    refute @redis.get("#{@key}#{TokenRefresh::LOCK_SUFFIX}"), "lock was not released"
  end

  test "parallel requests with a rejected refresh call the token endpoint once and all end at login" do
    refresh = stub_refresh.to_return do
      sleep REFRESH_DELAY
      json_response({ error: "invalid_grant" }, status: 400)
    end
    expire_access_token

    locations = []
    statuses = run_in_parallel(PARALLEL_REQUESTS) do |session|
      session.get root_path
      locations << session.response.location
    end

    assert_equal [ 303 ] * PARALLEL_REQUESTS, statuses
    assert_equal [ login_url ] * PARALLEL_REQUESTS, locations
    assert_requested refresh, times: 1
    assert_nil @redis.get(@key)
  end

  test "a request that loaded the session before a parallel refresh commits the refreshed tokens" do
    refresh, rotated = stub_refresh_success

    status_a = race_with_refresh

    assert_equal 200, status_a
    assert_requested refresh, times: 1
    tokens = stored_tokens(@redis, @key)
    assert_equal rotated[:access_token], tokens.fetch("access_token")
    assert_equal rotated[:refresh_token], tokens.fetch("refresh_token")
    assert_equal rotated[:id_token], tokens.fetch("id_token")
  end

  test "with refresh token reuse detection the requests after the race refresh without invalid_grant" do
    grants = stub_refresh_with_reuse_detection(@login_tokens[:refresh_token])

    assert_equal 200, race_with_refresh
    assert_equal [ :accepted ], grants

    get root_path
    assert_response :ok
    # Once the refreshed access token expires, the next refresh uses the rotated refresh token.
    travel ACCESS_TOKEN_LIFETIME.seconds
    get root_path
    assert_response :ok
    assert_equal [ :accepted, :accepted ], grants
  end

  test "a logout while another request of the session runs leaves the session deleted" do
    stub_request(:post, REVOCATION_ENDPOINT).to_return(status: 200)

    status_a = race_with do |request_b|
      request_b.delete logout_path
      assert_equal 303, request_b.response.status
    end

    assert_equal 200, status_a
    assert_nil @redis.get(@key), "the logged-out session was written back"
  end

  test "a rejected refresh while another request of the session runs leaves the session deleted" do
    stub_refresh.to_return(json_response({ error: "invalid_grant" }, status: 400))

    status_a = race_with do |request_b|
      travel (ACCESS_TOKEN_LIFETIME - Rails.configuration.x.token_refresh.margin + 1).seconds
      request_b.get root_path
      assert_equal 303, request_b.response.status
    end

    assert_equal 200, status_a
    assert_nil @redis.get(@key), "the ended session was written back"
  end

  private

  # Request B runs inside the refresh margin and refreshes while request A is in flight.
  def race_with_refresh
    race_with do |request_b|
      travel (ACCESS_TOKEN_LIFETIME - Rails.configuration.x.token_refresh.margin + 1).seconds
      request_b.get root_path
      assert_equal 200, request_b.response.status
    end
  end

  # Request A loads the session while the access token is outside the refresh margin and is held in
  # its Plans call. The block then runs request B with the same session cookie. A finishes afterwards
  # and commits its session. Returns A's status.
  def race_with
    entered, release = hold_first_subtree_request
    cookie = cookies[SESSION_COOKIE]
    [ TokenRefresh, SessionLock, HomeController, PlansClient, SessionsController, OidcLogout ].each(&:name)
    request_a = Thread.new do
      session = session_with_cookie(cookie)
      session.get root_path
      session.response.status
    end
    assert entered.pop(timeout: 5), "request A did not reach its Plans call"

    yield session_with_cookie(cookie)

    release << :go
    request_a.join(5)&.value || flunk("request A did not finish")
  ensure
    release&.close
  end

  # Holds the first Plans subtree request until the returned release queue is signalled.
  def hold_first_subtree_request
    entered = Queue.new
    release = Queue.new
    held = false
    mutex = Mutex.new
    stub_request(:get, subtree_url(TENANT_ID)).to_return do
      hold = mutex.synchronize { !held && (held = true) }
      if hold
        entered << :entered
        release.pop
      end
      { status: 200, body: subtree_fixture, headers: { "Content-Type" => "application/json" } }
    end
    [ entered, release ]
  end

  # A token endpoint with refresh token rotation and reuse detection (revokeRefreshToken: true):
  # only the latest refresh token is accepted. Returns the outcomes of the refresh grants.
  def stub_refresh_with_reuse_detection(initial_refresh_token)
    valid = initial_refresh_token
    grants = []
    mutex = Mutex.new
    stub_refresh.to_return do |request|
      presented = Rack::Utils.parse_query(request.body).fetch("refresh_token")
      mutex.synchronize do
        if presented == valid
          grants << :accepted
          valid = "refresh-rotated-#{SecureRandom.hex(16)}"
          json_response({
            access_token: sign_jwt({ iss: ISSUER, sub: SUBJECT, azp: CLIENT_ID, exp: Time.current.to_i + 900, jti: SecureRandom.hex(8) }),
            refresh_token: valid, token_type: "Bearer", expires_in: ACCESS_TOKEN_LIFETIME, refresh_expires_in: 1800
          })
        else
          grants << :rejected
          json_response({ error: "invalid_grant" }, status: 400)
        end
      end
    end
    grants
  end

  def session_with_cookie(cookie)
    open_session.tap do |session|
      session.https!
      session.cookies[SESSION_COOKIE] = cookie
    end
  end

  # Starts `count` threads, each with its own integration session carrying this session's cookie,
  # releases them together and returns their response statuses.
  def run_in_parallel(count)
    cookie = cookies[SESSION_COOKIE]
    sessions = Array.new(count) { session_with_cookie(cookie) }
    # Load the constants before the threads race for them.
    [ TokenRefresh, SessionLock, HomeController, PlansClient ].each(&:name)

    gate = Queue.new
    threads = sessions.map do |session|
      Thread.new do
        gate.pop
        yield session
        session.response.status
      end
    end
    count.times { gate << :go }
    threads.map(&:value)
  end

  def login_url
    "https://www.example.com#{login_path}"
  end
end
