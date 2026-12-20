require "test_helper"

# Minimal controller behind ApplicationController, so the tests exercise the real session store,
# timeout concern and CSRF protection without depending on the OIDC login (#248).
class SessionProbeController < ApplicationController
  skip_before_action :require_login
  # Test probe for session handling, not for authorization (#257).
  skip_after_action :verify_authorized

  def show
    render plain: form_authenticity_token
  end

  def sign_in
    start_session_timeouts
    session[:access_token] = params.require(:token)
    head :no_content
  end

  def mutate
    head :no_content
  end
end

class SessionLifecycleTest < ActionDispatch::IntegrationTest
  COOKIE = "_metricgate_session".freeze
  TOKEN = "eyJhbGciOiJSUzI1NiJ9.access-token-value.signature".freeze

  with_routing do |routes|
    routes.draw do
      get "probe" => "session_probe#show"
      post "probe/sign_in" => "session_probe#sign_in"
      match "probe" => "session_probe#mutate", via: %i[post patch put delete]
      get "login" => "sessions#new", as: :login
    end
  end

  setup do
    @original_redis = RedisSessionStore.redis
    @redis = FakeSessionRedis.new
    RedisSessionStore.redis = @redis
    https!
  end

  teardown do
    RedisSessionStore.redis = @original_redis
  end

  test "session cookie is hardened and carries only the session ID" do
    sign_in

    cookie = session_set_cookie
    assert_match(/;\s*secure(;|\z)/i, cookie)
    assert_match(/;\s*httponly(;|\z)/i, cookie)
    assert_match(/;\s*samesite=lax(;|\z)/i, cookie)

    value = cookie[/\A#{COOKIE}=([^;]*)/o, 1]
    assert_match(/\A\h{32}\z/, value)
    refute_includes CGI.unescape(value), "access-token-value"
    assert_includes @redis.data.fetch(session_key), TOKEN
  end

  test "session is stored in Redis under the configured prefix with the idle timeout as TTL" do
    sign_in

    prefix = Rails.application.config.session_options.fetch(:key_prefix)
    assert_equal "metricgate-web:session:", prefix
    assert_equal [ session_key ], @redis.data.keys
    assert session_key.start_with?(prefix)
    refute_includes session_key, cookies[COOKIE], "Redis key must use the hashed private session ID"
    assert_equal 30.minutes.to_i, @redis.ttls.fetch(session_key)
  end

  test "session within the idle timeout stays valid and records the activity" do
    sign_in

    travel 29.minutes
    get "/probe"

    assert_response :ok
    stored = JSON.parse(@redis.data.fetch(session_key))
    assert_equal Time.current.to_i, stored.fetch(SessionTimeouts::LAST_SEEN_AT)
  end

  test "session idle for 31 minutes redirects to login and is deleted in Redis" do
    sign_in
    key = session_key

    travel 31.minutes
    get "/probe"

    assert_redirected_to login_path
    refute @redis.data.key?(key)
  end

  test "session older than 8 hours redirects to login despite continuous activity" do
    sign_in
    key = session_key

    19.times do
      travel 25.minutes
      get "/probe"
      assert_response :ok
    end

    travel 10.minutes # 8 h 5 min since login, 10 min since the last request
    get "/probe"

    assert_redirected_to login_path
    refute @redis.data.key?(key)
  end

  test "mutating requests require a valid CSRF token" do
    with_forgery_protection do
      get "/probe"
      token = response.body

      post "/probe", params: { authenticity_token: token }
      assert_response :no_content

      post "/probe", params: { authenticity_token: "forged" }
      assert_response :unprocessable_content

      %i[post patch put delete].each do |verb|
        process verb, "/probe"
        assert_response :unprocessable_content, "#{verb.upcase} without CSRF token must be rejected"
      end
    end
  end

  test "Redis down returns the unavailable state" do
    sign_in
    @redis.down!

    get "/probe"

    assert_response :service_unavailable
    assert_includes response.body, "temporarily unavailable"
    refute_includes response.body, "Redis::CannotConnectError"
  end

  test "Redis down on a mutating request returns the unavailable state" do
    sign_in
    @redis.down!

    patch "/probe"

    assert_response :service_unavailable
  end

  test "session store is Redis, not the cookie store" do
    assert_equal RedisSessionStore, Rails.application.config.session_store
    refute_equal ActionDispatch::Session::CookieStore, Rails.application.config.session_store
    refute_includes Rails.application.middleware.map(&:klass), ActionDispatch::Session::CookieStore
  end

  test "session Redis client uses a non-zero DB index" do
    db = @original_redis.connection.fetch(:db)

    assert_equal 1, db
  end

  private

  def sign_in
    post "/probe/sign_in", params: { token: TOKEN }
    assert_response :no_content
  end

  def session_key
    sid = Rack::Session::SessionId.new(cookies[COOKIE])
    "#{Rails.application.config.session_options.fetch(:key_prefix)}#{sid.private_id}"
  end

  def session_set_cookie
    Array(response.headers["set-cookie"]).flat_map { |header| header.split("\n") }
      .find { |header| header.start_with?("#{COOKIE}=") }
      .tap { |header| assert header, "response sets no session cookie" }
  end

  def with_forgery_protection
    original = ActionController::Base.allow_forgery_protection
    ActionController::Base.allow_forgery_protection = true
    yield
  ensure
    ActionController::Base.allow_forgery_protection = original
  end
end
