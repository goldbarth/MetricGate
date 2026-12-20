class ServiceClient
  # HTTP 400 or 422: the service rejected the input. Forms show #errors at the matching field.
  class ValidationError < Error
    # Field errors from ProblemDetails `errors`, e.g. { name: ["required"] }; empty when the body has none.
    def errors = problem.errors
  end
end
