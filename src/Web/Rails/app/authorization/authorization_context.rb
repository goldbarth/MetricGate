# The caller as the Pundit policies see it (pundit_user): the session identity plus the caller's
# subtree, which is resolved lazily through SubtreeResolver and at most once per request.
#
# Mirrors the inputs of Bff.Auth.AdminAuthorizationService: realm roles, the tenant_id claim and the
# hierarchy from Plans. Every check fails closed: a missing identity has no roles, and a tenant_id that
# is not a UUID counts as no tenant, so it contains nothing and Plans is never asked for it.
class AuthorizationContext
  UUID = /\A\h{8}-\h{4}-\h{4}-\h{4}-\h{12}\z/

  def initialize(identity, resolver:)
    @identity = identity
    @resolver = resolver
  end

  def role_in?(allowed_roles)
    roles.intersect?(allowed_roles)
  end

  def root_admin?
    role_in?(Roles::ROOT_ADMIN_ONLY)
  end

  # The session's tenant_id if it is a UUID, else nil.
  def tenant_id
    candidate = @identity&.tenant_id
    candidate if candidate.is_a?(String) && candidate.match?(UUID)
  end

  # True if target_tenant_id lies within the caller's subtree (SubtreeContainment). False without a
  # tenant_id, without a target, or for a target absent from the caller's subtree; Plans is then not
  # called for the first two.
  def subtree_contains?(target_tenant_id)
    return false if tenant_id.nil? || target_tenant_id.blank?

    SubtreeContainment.contains?(target: target_tenant_id, root: tenant_id, hierarchy: subtree)
  end

  private

  def roles
    Array(@identity&.roles)
  end

  def subtree
    @subtree ||= @resolver.subtree(tenant_id)
  end
end
