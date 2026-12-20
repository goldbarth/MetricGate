# Landing page after login: the logged-in user's subtree (plan Phase 2 "First page", #254).
#
# Like the BFF's GET /api/subtree, the subtree is read for the session's tenant_id only. A session
# without a valid tenant_id (in the realm seed, root-admin has none) gets the forbidden state and
# Plans is not called. Service errors render their state through ApplicationController.
# Pundit authorization (#257) and Turbo Frame navigation (#265) come later.
class HomeController < ApplicationController
  UUID = /\A\h{8}-\h{4}-\h{4}-\h{4}-\h{12}\z/

  def show
    tenant_id = current_user.tenant_id
    return render_missing_tenant unless tenant_id.is_a?(String) && tenant_id.match?(UUID)

    @nodes = PlansClient.default.subtree(tenant_id)
    @names_by_id = @nodes.to_h { |node| [ node.id, node.name ] }
  end

  private

  def render_missing_tenant
    Rails.logger.warn("Subtree read denied: session carries no valid tenant_id")
    render "errors/forbidden", status: :forbidden
  end
end
