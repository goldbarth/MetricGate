# Per-request state for code outside controllers, such as the service clients. Reset after every request.
class Current < ActiveSupport::CurrentAttributes
  attribute :request_id
end
