# Hierarchy data for authorization (plan Phase 3 "Application", ADR-013): the caller's subtree as
# Plans returns it from GET /internal/tenants/{tenant_id}/subtree. Counterpart of Bff.Plans.SubtreeResolver.
#
# It only acquires data; SubtreeContainment decides. Policies reach it through AuthorizationContext and
# never through the fetch a page uses to render its data, so a change to how a page loads its data
# cannot change an authorization verdict (ADR-013: share the rule, not the data path).
class SubtreeResolver
  def initialize(plans_client: nil)
    @plans_client = plans_client
  end

  # The tenant and all its descendants, as a frozen array of PlansClient::TenantNode.
  # Service errors propagate and render their state through ApplicationController.
  def subtree(tenant_id)
    plans_client.subtree(tenant_id)
  end

  private

  def plans_client
    @plans_client ||= PlansClient.default
  end
end
