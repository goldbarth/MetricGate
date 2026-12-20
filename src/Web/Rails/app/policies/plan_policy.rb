# Plan definitions, with the role gates of the BFF's plan endpoints.
class PlanPolicy < ApplicationPolicy
  # owner_id is the tenant whose plans a list shows; authoring has no target tenant.
  Target = Data.define(:owner_id) do
    def self.policy_class = PlanPolicy

    def initialize(owner_id: nil) = super
  end

  # List an owner's plans (GET /api/plans): TenantAdmin + owner in subtree.
  def index?
    role_and_subtree?(Roles::TENANT_ADMIN, record.owner_id)
  end

  # Create a plan (POST /api/plans): RootAdminOnly.
  def create?
    role?(Roles::ROOT_ADMIN_ONLY)
  end

  # Update a plan (PATCH /api/plans/{id}): RootAdminOnly.
  def update?
    role?(Roles::ROOT_ADMIN_ONLY)
  end
end
