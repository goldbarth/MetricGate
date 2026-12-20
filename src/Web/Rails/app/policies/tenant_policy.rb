# Tenant actions, with the role gates of the BFF's tenant and subtree endpoints.
class TenantPolicy < ApplicationPolicy
  # The tenant an action targets: id of an existing tenant, parent_id of the new or future parent.
  Target = Data.define(:id, :parent_id) do
    def self.policy_class = TenantPolicy

    def initialize(id: nil, parent_id: nil) = super
  end

  # Subtree read of record.id (GET /api/subtree): like the BFF, no role gate, only containment.
  # The caller's own tenant needs no hierarchy lookup: the read fetches exactly that subtree.
  def show?
    return false if record.id.blank?
    return true if user.root_admin?

    record.id == user.tenant_id || user.subtree_contains?(record.id)
  end

  # Create a tenant under record.parent_id (POST /api/tenants): ResellerOrAbove + parent in subtree.
  def create?
    role_and_subtree?(Roles::RESELLER_OR_ABOVE, record.parent_id)
  end

  # Move record.id under record.parent_id (PATCH /api/tenants/{id}/parent): ResellerOrAbove + the
  # tenant and the new parent in subtree, so a move cannot push a tenant into a foreign subtree.
  def move?
    role_and_subtree?(Roles::RESELLER_OR_ABOVE, record.id, record.parent_id)
  end
end
