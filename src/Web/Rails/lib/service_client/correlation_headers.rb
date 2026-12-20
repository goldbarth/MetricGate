class ServiceClient
  # Forwards the W3C trace context (traceparent) and the Rails request ID on every outgoing request.
  class CorrelationHeaders < Faraday::Middleware
    REQUEST_ID_HEADER = "X-Request-Id".freeze

    def on_request(env)
      OpenTelemetry.propagation.inject(env.request_headers)

      request_id = Current.request_id
      env.request_headers[REQUEST_ID_HEADER] = request_id if request_id.present?
    end
  end
end
