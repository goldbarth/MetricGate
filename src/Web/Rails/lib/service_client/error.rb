class ServiceClient
  # Base class of the errors a service client raises (plan Phase 2 "ProblemDetails mapping").
  # ProblemDetailsMapping maps every non-success response, timeout and connection error to an error;
  # ApplicationController renders the matching UI state.
  #
  # The message holds only the HTTP status or the transport error class, never the response body.
  class Error < StandardError
    attr_reader :problem

    def initialize(message = nil, problem: Problem.empty)
      @problem = problem
      super(message || (problem.status ? "Service responded with HTTP #{problem.status}" : self.class.name))
    end

    def status = problem.status
    def detail = problem.detail
  end
end
