# Base of the Pundit policies (plan Phase 3 "Application"). Rails is the only place that checks whether
# a user may perform an action; Plans and Usage see only the service identity (ADR-012, ADR-014).
#
# `user` is an AuthorizationContext. Queries a policy does not define raise NoMethodError instead of
# silently allowing or denying.
class ApplicationPolicy
  attr_reader :user, :record

  def initialize(user, record)
    @user = user
    @record = record
  end

  private

  # Role-only gate for actions without a target tenant (the BFF's targetTenantId: null).
  def role?(allowed_roles)
    user.role_in?(allowed_roles)
  end

  # Port of AdminAuthorizationService.IsAuthorizedAsync for actions on one or more target tenants.
  # The role gate runs first, so a role failure makes no Plans call; root-admin bypasses subtree
  # containment; otherwise every target must lie within the caller's subtree. Unlike the BFF, a
  # targeted action without a target is denied rather than treated as role-only.
  def role_and_subtree?(allowed_roles, *target_tenant_ids)
    return false unless role?(allowed_roles)
    return false if target_tenant_ids.empty? || target_tenant_ids.any?(&:blank?)
    return true if user.root_admin?

    target_tenant_ids.all? { |target| user.subtree_contains?(target) }
  end
end
