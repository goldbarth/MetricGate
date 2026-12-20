class ServiceClient
  # HTTP 5xx, a timeout or a connection error: the service cannot answer. Renders the error state with retry.
  class Unavailable < Error
  end
end
