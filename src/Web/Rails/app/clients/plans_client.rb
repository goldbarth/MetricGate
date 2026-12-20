# Client for the Plans service (plan Phase 2 "First page").
#
# Every request carries a new Internal JWT (issuer `web`, audience `plans`); Plans answers its
# /internal endpoints on that service identity alone (Policies.Internal), so the caller decides
# whose data it asks for: the controller passes the session's tenant_id.
class PlansClient < ServiceClient
  # One tenant of a subtree, as returned by GET /internal/tenants/{id}/subtree
  # (TenantResponse in contracts/openapi/plans.json). parent_id is nil for the root tenant.
  TenantNode = Data.define(:id, :name, :type, :parent_id)

  def self.default
    new(Rails.application.config.x.service_clients.fetch(:plans))
  end

  # The tenant and all its descendants, as a frozen array of TenantNode.
  def subtree(tenant_id)
    get("/internal/tenants/#{ERB::Util.url_encode(tenant_id)}/subtree", as: TenantNode) || [].freeze
  end

  private

  def auth_headers
    { "Authorization" => "Bearer #{InternalJwt.mint(audience: "plans")}" }
  end
end
