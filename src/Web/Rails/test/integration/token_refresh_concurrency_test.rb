require "test_helper"

# Parallel requests of one session with an expired access token (#249, plan risk "Refresh-token
# race on parallel requests"). Each thread runs its own integration session with the same session
# cookie through the full Rails stack; the token endpoint answers slowly so the requests overlap.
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
    log_in_via_oidc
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

  private

  # Starts `count` threads, each with its own integration session carrying this session's cookie,
  # releases them together and returns their response statuses.
  def run_in_parallel(count)
    cookie = cookies[SESSION_COOKIE]
    sessions = Array.new(count) do
      open_session.tap do |session|
        session.https!
        session.cookies[SESSION_COOKIE] = cookie
      end
    end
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
