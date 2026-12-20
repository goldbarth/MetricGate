require "test_helper"
require "open3"
require "securerandom"
require "socket"

class OpentelemetryExportTest < ActiveSupport::TestCase
  test "production keeps serving the health check when the OTLP collector is unreachable" do
    probe = <<~RUBY
      require "rack/mock"
      request = Rack::MockRequest.new(Rails.application)
      abort "health check failed before export" unless request.get("https://localhost/up").status == 200
      abort "export to an unreachable collector succeeded" if OpenTelemetry.tracer_provider.force_flush(timeout: 5).zero?
      abort "health check failed after export" unless request.get("https://localhost/up").status == 200
    RUBY
    env = {
      "RAILS_ENV" => "production",
      "SECRET_KEY_BASE" => SecureRandom.hex(64),
      # The test process has no endpoint, so its initializer set OTEL_TRACES_EXPORTER=none; the child must not inherit it.
      "OTEL_TRACES_EXPORTER" => nil,
      "OTEL_SERVICE_NAME" => "web-rails",
      "OTEL_EXPORTER_OTLP_ENDPOINT" => "http://127.0.0.1:#{closed_port}",
      "OTEL_EXPORTER_OTLP_TIMEOUT" => "1",
      "OTEL_BSP_EXPORT_TIMEOUT" => "1000"
    }

    _, errors, status = Open3.capture3(env, RbConfig.ruby, Rails.root.join("bin/rails").to_s, "runner", probe)

    assert status.success?, errors
  end

  private

  def closed_port
    server = TCPServer.new("127.0.0.1", 0)
    server.addr[1]
  ensure
    server&.close
  end
end
