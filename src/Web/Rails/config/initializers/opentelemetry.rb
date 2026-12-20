# Traces for incoming Rails requests and outgoing Faraday calls.
#
# The standard OpenTelemetry environment variables configure the export:
# OTEL_EXPORTER_OTLP_ENDPOINT (OTLP over HTTP, for example http://jaeger:4318) and OTEL_SERVICE_NAME.
# Without an endpoint nothing is exported, but spans are still recorded so that log lines carry a trace id.
#
# Spans are exported by a background batch processor: an unreachable collector drops spans
# and logs the export error, it never fails or delays a request.
require "opentelemetry/sdk"
require "opentelemetry/exporter/otlp"
require "opentelemetry/instrumentation/rails"
require "opentelemetry/instrumentation/faraday"

unless ENV.key?("OTEL_EXPORTER_OTLP_ENDPOINT") || ENV.key?("OTEL_EXPORTER_OTLP_TRACES_ENDPOINT")
  ENV["OTEL_TRACES_EXPORTER"] ||= "none"
end

OpenTelemetry::SDK.configure do |c|
  c.service_name = ENV.fetch("OTEL_SERVICE_NAME", "web-rails")
  c.logger = Rails.logger
  # The Rails gem only bundles the component instrumentations; each one is enabled here.
  # Action Pack also installs the Rack middleware that opens the server span.
  c.use "OpenTelemetry::Instrumentation::ActionPack"
  c.use "OpenTelemetry::Instrumentation::ActionView"
  c.use "OpenTelemetry::Instrumentation::Faraday"
end
