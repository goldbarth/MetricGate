class ServiceClient
  # HTTP 401: the service rejected the caller's credentials. The session ends and the user logs in again.
  class Unauthenticated < Error
  end
end
