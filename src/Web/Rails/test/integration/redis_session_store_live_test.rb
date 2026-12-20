require "test_helper"

# Runs against a real Redis, e.g. the compose `redis` service:
#   RAILS_LIVE_REDIS=1 REDIS_URL=redis://localhost:$REDIS_PORT bin/rails test test/integration/redis_session_store_live_test.rb
class RedisSessionStoreLiveTest < ActionDispatch::IntegrationTest
  COOKIE = "_metricgate_session".freeze
  TOKEN = "live-access-token-#{SecureRandom.hex(8)}".freeze

  class LiveProbeController < ApplicationController
    skip_before_action :require_login
    # Test probe for session handling, not for authorization (#257).
    skip_after_action :verify_authorized

    def sign_in
      start_session_timeouts
      session[:access_token] = params.require(:token)
      head :no_content
    end
  end

  with_routing do |routes|
    routes.draw do
      post "live_probe/sign_in" => "redis_session_store_live_test/live_probe#sign_in"
    end
  end

  setup do
    skip "set RAILS_LIVE_REDIS=1 to run against a real Redis" unless ENV["RAILS_LIVE_REDIS"] == "1"
    @redis = RedisSessionStore.redis
    https!
  end

  teardown do
    @redis&.del(@key) if @key
  end

  test "real Redis holds the token under the prefixed key in a non-zero DB; the cookie holds only the ID" do
    post "/live_probe/sign_in", params: { token: TOKEN }
    assert_response :no_content

    cookie = Array(response.headers["set-cookie"]).flat_map { |header| header.split("\n") }
      .find { |header| header.start_with?("#{COOKIE}=") }
    refute_nil cookie
    refute_includes CGI.unescape(cookie), TOKEN
    assert_match(/\A#{COOKIE}=\h{32};/o, cookie)

    prefix = Rails.application.config.session_options.fetch(:key_prefix)
    @key = "#{prefix}#{Rack::Session::SessionId.new(cookies[COOKIE]).private_id}"
    db = @redis.connection.fetch(:db)
    refute_equal 0, db
    assert_includes @redis.get(@key), TOKEN
    assert_operator @redis.ttl(@key), :>, 0

    db0 = Redis.new(url: ENV.fetch("REDIS_URL", "redis://localhost:6379"), db: 0)
    refute db0.exists?(@key), "session key must not be written to DB 0"
  ensure
    db0&.close
  end
end
