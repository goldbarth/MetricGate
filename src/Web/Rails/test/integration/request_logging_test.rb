require "test_helper"

class RequestLoggingTest < ActionDispatch::IntegrationTest
  setup do
    @output = StringIO.new
    @capture = ActiveSupport::Logger.new(@output)
    Rails.logger.broadcast_to(@capture)
  end

  teardown do
    Rails.logger.stop_broadcasting_to(@capture)
  end

  test "a request is logged as a single JSON line with request id and trace id" do
    get rails_health_check_path

    assert_response :ok
    lines = @output.string.lines
    assert_equal 1, lines.size, @output.string
    entry = JSON.parse(lines.first)
    assert_equal response.request.request_id, entry.fetch("request_id")
    assert_equal response.headers.fetch("x-request-id"), entry.fetch("request_id")
    assert_match(/\A\h{32}\z/, entry.fetch("trace_id"))
    refute_equal "0" * 32, entry.fetch("trace_id")
    assert_equal "GET", entry.fetch("method")
    assert_equal "/up", entry.fetch("path")
    assert_equal 200, entry.fetch("status")
  end

  test "an unknown path writes no plain-text routing error" do
    get "/does-not-exist"

    assert_response :not_found
    assert @output.string.lines.all? { |line| JSON.parse(line) rescue false }, @output.string
  end

  test "OIDC callback parameters code and state are filtered in the log" do
    code = "authorization-code-#{SecureRandom.hex}"
    state = "state-#{SecureRandom.hex}"

    get rails_health_check_path, params: { code: code, state: state }

    assert_response :ok
    entry = JSON.parse(@output.string.lines.sole)
    assert_equal({ "code" => "[FILTERED]", "state" => "[FILTERED]" }, entry.fetch("params"))
    assert_equal "/up", entry.fetch("path")
    refute_includes @output.string, code
    refute_includes @output.string, state
  end

  test "token, session and key values never reach the log" do
    values = {
      token: "token-#{SecureRandom.hex}",
      id_token: "id-token-#{SecureRandom.hex}",
      refresh_token: "refresh-token-#{SecureRandom.hex}",
      access_token: "access-token-#{SecureRandom.hex}",
      client_secret: "client-secret-#{SecureRandom.hex}"
    }
    session_id = "session-#{SecureRandom.hex}"
    bearer = "bearer-#{SecureRandom.hex}"

    get rails_health_check_path, params: values,
      headers: { "Cookie" => "_metric_gate_web_session=#{session_id}", "Authorization" => "Bearer #{bearer}" }

    assert_response :ok
    entry = JSON.parse(@output.string.lines.sole)
    assert_equal values.keys.map(&:to_s).index_with("[FILTERED]"), entry.fetch("params")
    [ *values.values, session_id, bearer ].each { |value| refute_includes @output.string, value }
  end
end
