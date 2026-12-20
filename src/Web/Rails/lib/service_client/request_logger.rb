require "json"

class ServiceClient
  # Logs one JSON line per outgoing attempt: method, URL without query, status or error class, duration and headers.
  # Credential headers are redacted; bodies, error messages and response headers are never logged.
  class RequestLogger < Faraday::Middleware
    REDACTED_HEADERS = %w[authorization x-api-key].freeze
    FILTERED = "[FILTERED]".freeze

    def initialize(app, logger:)
      super(app)
      @logger = logger
    end

    def call(env)
      started = Process.clock_gettime(Process::CLOCK_MONOTONIC)
      @app.call(env).on_complete do |response_env|
        log(env, started, status: response_env.status)
      end
    rescue Faraday::Error => e
      log(env, started, error: e.class.name)
      raise
    end

    private

    def log(env, started, **outcome)
      url = env.url.dup
      url.query = nil

      @logger.info({
        event: "service_client.request",
        method: env.method.to_s.upcase,
        url: url.to_s,
        **outcome,
        duration_ms: ((Process.clock_gettime(Process::CLOCK_MONOTONIC) - started) * 1000).round(1),
        headers: redacted(env.request_headers)
      }.to_json)
    end

    def redacted(headers)
      headers.to_h { |name, value| [ name, REDACTED_HEADERS.include?(name.to_s.downcase) ? FILTERED : value ] }
    end
  end
end
