require "test_helper"

class ServiceClientTest < ActiveSupport::TestCase
  BASE_URL = "http://plans.test".freeze

  class TestClient < ServiceClient
    public :get, :post, :put, :patch, :delete

    def initialize(settings, auth: {}, **options)
      @auth = auth
      super(settings, **options)
    end

    private

    def auth_headers
      @auth
    end
  end

  test "retries a GET that times out twice and then succeeds" do
    stub_request(:get, "#{BASE_URL}/tenants").to_timeout.then.to_timeout.then.to_return(status: 200, body: "ok")

    response = client(retries: 2).get("/tenants")

    assert_equal 200, response.status
    assert_equal "ok", response.body
    assert_requested :get, "#{BASE_URL}/tenants", times: 3
  end

  test "gives up on a GET after the configured number of retries" do
    stub_request(:get, "#{BASE_URL}/tenants").to_timeout

    assert_raises(*ServiceClient::RETRYABLE_EXCEPTIONS) { client(retries: 2).get("/tenants") }

    assert_requested :get, "#{BASE_URL}/tenants", times: 3
  end

  test "does not retry a GET when retries are set to zero" do
    stub_request(:get, "#{BASE_URL}/tenants").to_timeout

    assert_raises(*ServiceClient::RETRYABLE_EXCEPTIONS) { client(retries: 0).get("/tenants") }

    assert_requested :get, "#{BASE_URL}/tenants", times: 1
  end

  test "sends a POST that times out exactly once" do
    stub_request(:post, "#{BASE_URL}/tenants").to_timeout

    assert_raises(*ServiceClient::RETRYABLE_EXCEPTIONS) { client(retries: 2).post("/tenants", body: "{}") }

    assert_requested :post, "#{BASE_URL}/tenants", times: 1
  end

  test "never retries PUT, PATCH or DELETE" do
    %i[put patch delete].each do |method|
      stub_request(method, "#{BASE_URL}/tenants/1").to_timeout

      assert_raises(*ServiceClient::RETRYABLE_EXCEPTIONS) do
        method == :delete ? client(retries: 2).delete("/tenants/1") : client(retries: 2).public_send(method, "/tenants/1", body: "{}")
      end

      assert_requested method, "#{BASE_URL}/tenants/1", times: 1
    end
  end

  test "forwards traceparent and the Rails request ID" do
    stub_request(:get, "#{BASE_URL}/tenants").to_return(status: 200)
    trace_id = nil

    Current.set(request_id: "request-123") do
      OpenTelemetry.tracer_provider.tracer("service-client-test").in_span("parent") do |span|
        trace_id = span.context.hex_trace_id
        client.get("/tenants")
      end
    end

    assert_requested(:get, "#{BASE_URL}/tenants") do |request|
      request.headers["Traceparent"]&.match?(/\A00-#{trace_id}-\h{16}-\h{2}\z/) &&
        request.headers["X-Request-Id"] == "request-123"
    end
  end

  test "forwards traceparent and the request ID on every retry" do
    stub_request(:get, "#{BASE_URL}/tenants").to_timeout.then.to_return(status: 200)

    Current.set(request_id: "request-456") do
      OpenTelemetry.tracer_provider.tracer("service-client-test").in_span("parent") { client.get("/tenants") }
    end

    assert_requested(:get, "#{BASE_URL}/tenants", times: 2) do |request|
      request.headers.key?("Traceparent") && request.headers["X-Request-Id"] == "request-456"
    end
  end

  test "applies the configured timeouts" do
    connection = client(open_timeout: 1.5, read_timeout: 7).instance_variable_get(:@connection)

    assert_equal 1.5, connection.options.open_timeout
    assert_equal 7, connection.options.read_timeout
  end

  test "logs no bearer token, API key or signing key" do
    signing_key = Rails.application.config.x.internal_jwt.signing_key
    token = InternalJwt.mint(audience: "plans")
    api_key = "mg_demo_#{SecureRandom.hex(16)}"
    stub_request(:get, "#{BASE_URL}/tenants").to_timeout.then.to_return(status: 200)
    stub_request(:post, "#{BASE_URL}/check").to_timeout
    log = StringIO.new
    capture = ActiveSupport::Logger.new(log)
    Rails.logger.broadcast_to(capture)

    begin
      client = TestClient.new(settings, auth: { "Authorization" => "Bearer #{token}", "X-Api-Key" => api_key })
      client.get("/tenants")
      assert_raises(*ServiceClient::RETRYABLE_EXCEPTIONS) { client.post("/check", body: "{}") }
    ensure
      Rails.logger.stop_broadcasting_to(capture)
    end

    lines = log.string.lines
    assert_equal 3, lines.count { |line| line.include?("service_client.request") }, log.string
    assert lines.any? { |line| line.include?(%("Authorization":"[FILTERED]")) && line.include?(%("X-Api-Key":"[FILTERED]")) }, log.string
    [ token, api_key, signing_key ].each do |secret|
      refute lines.any? { |line| line.include?(secret) }, "log contains a credential: #{log.string}"
    end
  end

  test "reads per-service settings from the environment" do
    env = {
      "USAGE_API_URL" => "http://usage.test",
      "USAGE_OPEN_TIMEOUT_SECONDS" => "0.5",
      "USAGE_READ_TIMEOUT_SECONDS" => "3",
      "USAGE_GET_RETRIES" => "4",
      "USAGE_RETRY_BACKOFF_SECONDS" => "0.25"
    }

    settings = ServiceClient::Settings.from_env("USAGE", env)

    assert_equal ServiceClient::Settings.new(base_url: "http://usage.test", open_timeout: 0.5, read_timeout: 3.0, retries: 4, retry_backoff: 0.25), settings
  end

  private

  def client(**overrides)
    TestClient.new(settings(**overrides))
  end

  def settings(retries: 2, open_timeout: 1, read_timeout: 1)
    ServiceClient::Settings.new(base_url: BASE_URL, open_timeout: open_timeout, read_timeout: read_timeout, retries: retries, retry_backoff: 0)
  end
end
