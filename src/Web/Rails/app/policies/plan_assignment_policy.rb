# Plan assignments, with the role gate of the BFF's assignment endpoint.
class PlanAssignmentPolicy < ApplicationPolicy
  # tenant_id is the tenant the plan is assigned to.
  Target = Data.define(:tenant_id) do
    def self.policy_class = PlanAssignmentPolicy
  end

  # Assign a plan (POST /api/tenants/{id}/plan): ResellerOrAbove + tenant in subtree.
  # The ceiling check stays a Plans domain rule (ADR-002).
  def create?
    role_and_subtree?(Roles::RESELLER_OR_ABOVE, record.tenant_id)
  end
end
