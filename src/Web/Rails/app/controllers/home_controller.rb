# Landing page after login: the logged-in user's subtree (plan Phase 2 "First page", #254).
#
# Like the BFF's GET /api/subtree, the subtree is read for the session's tenant_id only. TenantPolicy#show?
# denies a session without a valid tenant_id (in the realm seed, root-admin has none) with the forbidden
# state before Plans is called. The read path applies SubtreeContainment to the fetched data, so the page
# renders no node outside the caller's subtree (ADR-013). Service errors render their state through
# ApplicationController. Turbo Frame navigation (#265) comes later.
class HomeController < ApplicationController
  def show
    tenant_id = pundit_user.tenant_id
    authorize TenantPolicy::Target.new(id: tenant_id), :show?

    nodes = PlansClient.default.subtree(tenant_id)
    @nodes = nodes.select do |node|
      SubtreeContainment.contains?(target: node.id, root: tenant_id, hierarchy: nodes)
    end
    @names_by_id = @nodes.to_h { |node| [ node.id, node.name ] }
  end
end
