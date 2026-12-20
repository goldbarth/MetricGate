require "test_helper"

class TracingTest < ActionDispatch::IntegrationTest
  # The tracer provider is global and processors cannot be removed, so one in-memory exporter serves every test.
  EXPORTER = OpenTelemetry::SDK::Trace::Export::InMemorySpanExporter.new
  OpenTelemetry.tracer_provider.add_span_processor(OpenTelemetry::SDK::Trace::Export::SimpleSpanProcessor.new(EXPORTER))

  setup do
    EXPORTER.reset
  end

  test "a request produces a server span for service web-rails" do
    get rails_health_check_path

    assert_response :ok
    span = EXPORTER.finished_spans.find { |s| s.kind == :server }
    assert span, "no server span in #{EXPORTER.finished_spans.map(&:name)}"
    assert_equal "web-rails", span.resource.attribute_enumerator.to_h.fetch("service.name")
    assert_equal "GET", span.attributes.fetch("http.request.method")
  end
end
