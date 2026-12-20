# Usage reports (plan Phase 7): only tenants in the caller's subtree.
class UsageReportPolicy < ApplicationPolicy
  # tenant_id is the tenant the report covers.
  Target = Data.define(:tenant_id) do
    def self.policy_class = UsageReportPolicy
  end

  # Show a tenant's usage report (GET /internal/reports/usage/{tenantId}): TenantAdmin + tenant in subtree.
  def show?
    role_and_subtree?(Roles::TENANT_ADMIN, record.tenant_id)
  end
end
