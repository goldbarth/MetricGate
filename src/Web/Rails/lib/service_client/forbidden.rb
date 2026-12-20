class ServiceClient
  # HTTP 403: the caller may not access the resource. Renders the locked state.
  class Forbidden < Error
  end
end
