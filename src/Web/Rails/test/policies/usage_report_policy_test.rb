require "test_helper"

class UsageReportPolicyTest < ActiveSupport::TestCase
  include PolicyTestHelpers

  POLICY = UsageReportPolicy
  Target = UsageReportPolicy::Target

  # TenantAdmin + tenant in subtree.
  test_role_matrix :show?, {
    "root-admin" => [ true, true ],
    "reseller-admin" => [ true, false ],
    "customer-admin" => [ true, false ],
    "no role" => [ false, false ]
  } do |target|
    Target.new(tenant_id: target)
  end

  test "a role failure or root-admin makes no hierarchy lookup" do
    assert_not UsageReportPolicy.new(context_for("no role"), Target.new(tenant_id: CUSTOMER_TENANT)).show?
    assert UsageReportPolicy.new(context_for("root-admin"), Target.new(tenant_id: FOREIGN_TENANT)).show?
    assert_no_hierarchy_lookup
  end

  test "a session without tenant_id and without root-admin is denied without a lookup" do
    [ [ Roles::RESELLER_ADMIN ], [ Roles::CUSTOMER_ADMIN ], [] ].each do |roles|
      context = caller_with(roles: roles, tenant_id: nil)

      assert_not UsageReportPolicy.new(context, Target.new(tenant_id: CUSTOMER_TENANT)).show?, roles.inspect
    end
    assert_no_hierarchy_lookup
  end

  test "a missing tenant is denied, also for root-admin" do
    assert_not UsageReportPolicy.new(context_for("root-admin"), Target.new(tenant_id: nil)).show?
  end

  test "Pundit finds the policy for the target" do
    assert_instance_of UsageReportPolicy,
      Pundit.policy!(context_for("root-admin"), Target.new(tenant_id: CUSTOMER_TENANT))
  end
end
