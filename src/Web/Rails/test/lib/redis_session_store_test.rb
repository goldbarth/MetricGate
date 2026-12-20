require "test_helper"

# Session writes against tokens that a parallel TokenRefresh stored (#303), at the store level so a
# write between the transaction's read and its MULTI can be injected deterministically.
class RedisSessionStoreTest < ActiveSupport::TestCase
  TOKENS = RedisSessionStore::TOKENS
  OLD_TOKENS = { "access_token" => "access-old", "refresh_token" => "refresh-old", "expires_at" => 1_000 }.freeze
  NEW_TOKENS = { "access_token" => "access-new", "refresh_token" => "refresh-new", "expires_at" => 1_300 }.freeze

  # Writes `on_get` once, right after the first GET of the session key inside a WATCH, like a
  # refresh that commits between the store's read and its MULTI. `always:` repeats it on every GET.
  class InterleavingRedis < FakeSessionRedis
    def initialize(key, on_get, always: false)
      super()
      @key = key
      @on_get = on_get
      @always = always
      @watching = false
    end

    def watch(*keys, &block)
      @watching = true
      super
    ensure
      @watching = false
    end

    def get(key)
      value = super
      if @watching && key == @key && @on_get
        set(@key, @on_get.call, keepttl: true)
        @on_get = nil unless @always
      end
      value
    end
  end

  setup do
    @original_redis = RedisSessionStore.redis
    @store = RedisSessionStore.new(->(_env) { [ 200, {}, [] ] }, key_prefix: "test:session:", ttl: 1800)
    @sid = Rack::Session::SessionId.new(SecureRandom.hex(16))
    @key = RedisSessionStore.redis_key("test:session:", @sid)
  end

  teardown do
    RedisSessionStore.redis = @original_redis
  end

  test "a request that did not change the tokens writes the tokens stored by a parallel refresh" do
    use_redis FakeSessionRedis.new
    store_session("user" => "u", TOKENS => OLD_TOKENS, "session_last_seen_at" => 1)
    request = new_request
    session = load_session(request)

    store_session("user" => "u", TOKENS => NEW_TOKENS, "session_last_seen_at" => 1)
    assert write(request, session.merge("session_last_seen_at" => 2))

    assert_equal({ "user" => "u", TOKENS => NEW_TOKENS, "session_last_seen_at" => 2 }, stored_session)
  end

  test "a refresh that lands between the read and the write retries and keeps the refreshed tokens" do
    refreshed = JSON.generate("user" => "u", TOKENS => NEW_TOKENS, "session_last_seen_at" => 1)
    use_redis InterleavingRedis.new(@key, -> { refreshed })
    store_session("user" => "u", TOKENS => OLD_TOKENS, "session_last_seen_at" => 1)
    request = new_request
    session = load_session(request)

    assert write(request, session.merge("session_last_seen_at" => 2))

    assert_equal NEW_TOKENS, stored_session.fetch(TOKENS)
    assert_equal 2, stored_session.fetch("session_last_seen_at")
  end

  test "a request that set new tokens writes them" do
    use_redis FakeSessionRedis.new
    store_session("user" => "u", TOKENS => OLD_TOKENS)
    request = new_request
    session = load_session(request)

    assert write(request, session.merge(TOKENS => NEW_TOKENS))

    assert_equal NEW_TOKENS, stored_session.fetch(TOKENS)
  end

  test "an in-place change of the loaded tokens counts as a change" do
    use_redis FakeSessionRedis.new
    store_session("user" => "u", TOKENS => OLD_TOKENS.dup)
    request = new_request
    session = load_session(request)
    session[TOKENS]["access_token"] = "access-changed"

    assert write(request, session)

    assert_equal "access-changed", stored_session.dig(TOKENS, "access_token")
  end

  test "a session without tokens is written as it is" do
    use_redis FakeSessionRedis.new
    request = new_request
    load_session(request)

    assert write(request, "omniauth.state" => "s")

    assert_equal({ "omniauth.state" => "s" }, stored_session)
    assert_equal 1800, RedisSessionStore.redis.ttls.fetch(@key)
  end

  test "the session is not saved when every attempt loses against a concurrent write" do
    use_redis InterleavingRedis.new(@key, -> { JSON.generate(TOKENS => NEW_TOKENS) }, always: true)
    store_session("user" => "u", TOKENS => OLD_TOKENS)
    request = new_request
    session = load_session(request)

    refute write(request, session.merge("session_last_seen_at" => 2))

    assert_equal({ TOKENS => NEW_TOKENS }, stored_session)
  end

  test "a session deleted after it was loaded is not written back" do
    use_redis FakeSessionRedis.new
    store_session("user" => "u", TOKENS => OLD_TOKENS)
    request = new_request
    session = load_session(request)

    RedisSessionStore.redis.del(@key)

    assert write(request, session.merge("session_last_seen_at" => 2))
    assert_nil RedisSessionStore.redis.get(@key)
  end

  test "a session deleted after it was loaded is not written back with new tokens either" do
    use_redis FakeSessionRedis.new
    store_session("user" => "u", TOKENS => OLD_TOKENS)
    request = new_request
    session = load_session(request)

    RedisSessionStore.redis.del(@key)

    assert write(request, session.merge(TOKENS => NEW_TOKENS))
    assert_nil RedisSessionStore.redis.get(@key)
  end

  test "a session deleted after it was loaded leaves no WATCH on a real Redis connection" do
    skip "set RAILS_LIVE_REDIS=1 to run against a real Redis" unless ENV["RAILS_LIVE_REDIS"] == "1"
    redis = @original_redis
    use_redis redis
    store_session("user" => "u", TOKENS => OLD_TOKENS)
    request = new_request
    session = load_session(request)
    redis.del(@key)

    assert write(request, session)

    # A lingering WATCH on the deleted key would abort the next transaction on the shared connection.
    other = Redis.new(url: ENV.fetch("REDIS_URL", "redis://localhost:6379"), db: redis._client.db)
    other.set(@key, "changed")
    assert_equal [ "OK" ], redis.multi { |transaction| transaction.set("#{@key}:probe", "x", ex: 5) }
  ensure
    if redis
      redis.del(@key, "#{@key}:probe")
      other&.close
    end
  end

  private

  def use_redis(redis)
    RedisSessionStore.redis = redis
  end

  def new_request
    ActionDispatch::Request.new(Rack::MockRequest.env_for("/"))
  end

  def store_session(data)
    RedisSessionStore.redis.set(@key, JSON.generate(data), ex: 1800)
  end

  def stored_session
    JSON.parse(RedisSessionStore.redis.get(@key))
  end

  def load_session(request)
    _sid, data = @store.send(:find_session, request, @sid)
    data
  end

  def write(request, session)
    @store.send(:write_session, request, @sid, session, {})
  end
end
