class ServiceClient
  # Maps every response outside 2xx, and every timeout or connection error, to a ServiceClient::Error
  # (plan Phase 2 "ProblemDetails mapping"):
  #
  #   400 / 422                       ValidationError (field errors from ProblemDetails `errors`)
  #   401                             Unauthenticated
  #   403                             Forbidden
  #   404                             NotFound
  #   409                             Conflict (ProblemDetails `detail`)
  #   429, 5xx, timeout, connection   Unavailable (temporary; the UI offers a retry)
  #
  # Any other status raises the base ServiceClient::Error. Mapping uses the status code; a body that
  # is not ProblemDetails only leaves title, detail and errors empty.
  #
  # Runs outside the retry middleware, so retries see the original Faraday errors.
  class ProblemDetailsMapping < Faraday::Middleware
    STATUS_ERRORS = {
      400 => ValidationError,
      401 => Unauthenticated,
      403 => Forbidden,
      404 => NotFound,
      409 => Conflict,
      422 => ValidationError,
      429 => Unavailable
    }.freeze
    TRANSPORT_ERRORS = [ Faraday::TimeoutError, Faraday::ConnectionFailed, Faraday::SSLError ].freeze

    def call(env)
      @app.call(env).on_complete { |response_env| raise_for(response_env) }
    rescue *TRANSPORT_ERRORS => e
      raise Unavailable, "Service unreachable: #{e.class.name}"
    end

    private

    def raise_for(response_env)
      status = response_env.status
      return if (200..299).cover?(status)

      raise error_class(status).new(problem: Problem.from_response(status, response_env.body))
    end

    def error_class(status)
      STATUS_ERRORS.fetch(status) { status >= 500 ? Unavailable : Error }
    end
  end
end
