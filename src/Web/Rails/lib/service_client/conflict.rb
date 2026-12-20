class ServiceClient
  # HTTP 409: the request conflicts with the current state. Renders the conflict state with #detail.
  class Conflict < Error
  end
end
