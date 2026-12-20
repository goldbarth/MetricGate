# One JSON line per request instead of the multi-line Rails request log.
#
# Each line carries the request id and the OpenTelemetry trace id, so a log line leads to its trace in Jaeger.
# Parameters are logged as Rails filters them (config/initializers/filter_parameter_logging.rb).
# Headers, cookies and the session are never logged.
Rails.application.configure do
  config.lograge.enabled = true
  config.lograge.formatter = Lograge::Formatters::Json.new

  # Exceptions Rails answers with a fixed status (unknown route: 404) would otherwise add a multi-line
  # plain-text entry. Unexpected errors (500) keep their backtrace.
  config.action_dispatch.log_rescued_responses = false

  config.lograge.custom_payload do |controller|
    span_context = OpenTelemetry::Trace.current_span.context

    {
      request_id: controller.request.request_id,
      trace_id: (span_context.hex_trace_id if span_context.valid?)
    }
  end

  config.lograge.custom_options = lambda do |event|
    params = event.payload[:params]&.except("controller", "action", "format")

    { params: params.presence }.compact
  end
end
