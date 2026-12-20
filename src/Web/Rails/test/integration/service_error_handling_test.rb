require "test_helper"

# Controller behind ApplicationController that calls a real ServiceClient against WebMock, so the tests
# exercise the ProblemDetails mapping and ApplicationController's rescue_from handlers together (#252).
class ServiceErrorProbeController < ApplicationController
  skip_before_action :require_login
  # Test probe for session handling, not for authorization (#257).
  skip_after_action :verify_authorized

  Tenant = Data.define(:id, :name)

  class ProbeClient < ServiceClient
    def tenant = get("/tenants/1", as: Tenant)
  end

  def sign_in
    start_session_timeouts
    session[:probe] = "signed-in"
    head :no_content
  end

  def show
    tenant = ProbeClient.new(ServiceClient::Settings.new(
      base_url: ServiceErrorHandlingTest::BASE_URL, open_timeout: 1, read_timeout: 1, retries: 0, retry_backoff: 0
    )).tenant
    render plain: tenant.name
  end
end

class ServiceErrorHandlingTest < ActionDispatch::IntegrationTest
  BASE_URL = "http://plans.test".freeze
  COOKIE = "_metricgate_session".freeze
  PROBLEM_JSON = { "Content-Type" => "application/problem+json" }.freeze

  with_routing do |routes|
    routes.draw do
      post "probe/sign_in" => "service_error_probe#sign_in"
      get "probe" => "service_error_probe#show"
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

  test "a successful response renders the value type" do
    stub_backend(status: 200, body: { id: "t-1", name: "Acme" }.to_json)

    get "/probe"

    assert_response :ok
    assert_equal "Acme", response.body
  end

  test "Unauthenticated deletes the session and redirects to login" do
    sign_in
    key = session_key
    assert @redis.data.key?(key)
    stub_backend(status: 401, body: { title: "Unauthorized", status: 401 }.to_json)

    get "/probe"

    assert_redirected_to login_path
    assert_response :see_other
    refute @redis.data.key?(key), "session must be deleted in Redis"
  end

  test "Forbidden renders the locked state with 403" do
    stub_backend(status: 403, body: { title: "Forbidden", status: 403 }.to_json)

    get "/probe"

    assert_response :forbidden
    assert_select "[data-state=forbidden]"
  end

  test "NotFound renders the not-found state with 404" do
    stub_backend(status: 404, body: { title: "Not Found", status: 404 }.to_json)

    get "/probe"

    assert_response :not_found
    assert_select "[data-state=not-found]"
  end

  test "Conflict renders the conflict state with the ProblemDetails detail and 409" do
    stub_backend(status: 409, body: { title: "Conflict", status: 409, detail: "Tenant <b>still</b> has child tenants." }.to_json)

    get "/probe"

    assert_response :conflict
    assert_select "[data-state=conflict]", text: /Tenant <b>still<\/b> has child tenants\./
    refute_includes response.body, "<b>still</b>", "detail must be HTML-escaped"
  end

  test "Unavailable renders the error state with retry and 503" do
    stub_backend(status: 500, body: "<h1>boom</h1>")

    get "/probe"

    assert_response :service_unavailable
    assert_includes response.body, "temporarily unavailable"
    assert_select "a[href='/probe']", text: "Try again"
    refute_includes response.body, "boom"
  end

  test "a timeout and a refused connection render the error state with 503" do
    [ -> { stub_request(:get, "#{BASE_URL}/tenants/1").to_timeout },
      -> { stub_request(:get, "#{BASE_URL}/tenants/1").to_raise(Errno::ECONNREFUSED) } ].each do |stub|
      stub.call

      get "/probe"

      assert_response :service_unavailable
    end
  end

  test "ValidationError without a form renders the field errors with 422" do
    stub_backend(status: 422, body: { title: "Validation failed", errors: { "name" => [ "required" ] } }.to_json)

    get "/probe"

    assert_response :unprocessable_content
    assert_select "[data-state=validation-error] li", text: "name: required"
  end

  test "ValidationError without field errors renders the ProblemDetails detail with 422" do
    stub_backend(status: 422, body: { title: "Domain rule violation", detail: "Plan quota must be positive" }.to_json)

    get "/probe"

    assert_response :unprocessable_content
    assert_select "[data-state=validation-error] p", text: "Plan quota must be positive"
  end

  test "an unmapped status renders the unexpected state with 500 and no retry" do
    stub_backend(status: 410, body: { title: "Gone", status: 410 }.to_json)

    get "/probe"

    assert_response :internal_server_error
    assert_select "[data-state=unexpected]"
    assert_select "a", text: "Try again", count: 0
  end

  test "a response without a required member renders the unexpected state with 500 and no retry" do
    stub_backend(status: 200, body: { id: "t-1" }.to_json)

    get "/probe"

    assert_response :internal_server_error
    assert_select "[data-state=unexpected]"
    assert_select "a", text: "Try again", count: 0
  end

  test "a 2xx body that is not JSON renders the error state with 503" do
    stub_backend(status: 200, body: "<html>proxy page</html>")

    get "/probe"

    assert_response :service_unavailable
    assert_includes response.body, "temporarily unavailable"
  end

  test "service errors other than Unauthenticated keep the session" do
    sign_in
    key = session_key
    stub_backend(status: 403, body: "")

    get "/probe"

    assert_response :forbidden
    assert @redis.data.key?(key)
  end

  private

  def stub_backend(status:, body:)
    stub_request(:get, "#{BASE_URL}/tenants/1").to_return(status: status, headers: PROBLEM_JSON, body: body)
  end

  def sign_in
    post "/probe/sign_in"
    assert_response :no_content
  end

  def session_key
    sid = Rack::Session::SessionId.new(cookies[COOKIE])
    "#{Rails.application.config.session_options.fetch(:key_prefix)}#{sid.private_id}"
  end
end
