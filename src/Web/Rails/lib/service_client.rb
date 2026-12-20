require "faraday"
require "faraday/retry"

# Base class for the Plans, Usage and Enforcement clients (plan Phase 2 "Service clients (foundation)").
#
# - Open and read timeouts come from the service's Settings.
# - Only GET requests are retried, on timeouts and connection errors, with exponential backoff.
#   POST, PATCH, PUT and DELETE are sent exactly once.
# - Every attempt carries the W3C traceparent of the current trace and the Rails request ID.
# - Each attempt is logged with Authorization and X-Api-Key redacted.
#
# Subclasses override #auth_headers, for example with an Internal JWT per request:
#
#   def auth_headers = { "Authorization" => "Bearer #{InternalJwt.mint(audience: "plans")}" }
class ServiceClient
  RETRYABLE_METHODS = %i[get].freeze
  RETRYABLE_EXCEPTIONS = [ Faraday::TimeoutError, Faraday::ConnectionFailed ].freeze
  RETRY_BACKOFF_FACTOR = 2

  # Connection settings per service; see config/initializers/service_clients.rb.
  Settings = Data.define(:base_url, :open_timeout, :read_timeout, :retries, :retry_backoff) do
    # Reads <PREFIX>_API_URL, <PREFIX>_OPEN_TIMEOUT_SECONDS, <PREFIX>_READ_TIMEOUT_SECONDS,
    # <PREFIX>_GET_RETRIES and <PREFIX>_RETRY_BACKOFF_SECONDS.
    def self.from_env(prefix, env = ENV)
      new(
        base_url: env["#{prefix}_API_URL"],
        open_timeout: Float(env.fetch("#{prefix}_OPEN_TIMEOUT_SECONDS", "2")),
        read_timeout: Float(env.fetch("#{prefix}_READ_TIMEOUT_SECONDS", "5")),
        retries: Integer(env.fetch("#{prefix}_GET_RETRIES", "2")),
        retry_backoff: Float(env.fetch("#{prefix}_RETRY_BACKOFF_SECONDS", "0.1"))
      )
    end
  end

  def initialize(settings, logger: Rails.logger)
    @connection = Faraday.new(url: settings.base_url) do |f|
      f.options.open_timeout = settings.open_timeout
      f.options.read_timeout = settings.read_timeout
      f.request :retry,
        max: settings.retries,
        interval: settings.retry_backoff,
        backoff_factor: RETRY_BACKOFF_FACTOR,
        interval_randomness: 0.5,
        methods: RETRYABLE_METHODS,
        exceptions: RETRYABLE_EXCEPTIONS,
        retry_statuses: []
      f.use CorrelationHeaders
      f.use RequestLogger, logger: logger
      f.adapter Faraday.default_adapter
    end
  end

  def inspect
    "#<#{self.class.name}>"
  end

  private

  # Headers that authenticate one logical request; called once per request, so tokens are minted per request.
  def auth_headers
    {}
  end

  def get(path, params: {}, headers: {})
    request(:get, path, params: params, headers: headers)
  end

  def post(path, body: nil, headers: {})
    request(:post, path, body: body, headers: headers)
  end

  def put(path, body: nil, headers: {})
    request(:put, path, body: body, headers: headers)
  end

  def patch(path, body: nil, headers: {})
    request(:patch, path, body: body, headers: headers)
  end

  def delete(path, headers: {})
    request(:delete, path, headers: headers)
  end

  def request(method, path, params: {}, body: nil, headers: {})
    @connection.run_request(method, path, body, auth_headers.merge(headers)) do |req|
      req.params.update(params) if params.present?
    end
  end
end
