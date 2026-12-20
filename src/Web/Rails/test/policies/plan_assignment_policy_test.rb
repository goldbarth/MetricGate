require "test_helper"

class PlanAssignmentPolicyTest < ActiveSupport::TestCase
  include PolicyTestHelpers

  POLICY = PlanAssignmentPolicy
  Target = PlanAssignmentPolicy::Target

  # ResellerOrAbove + tenant in subtree.
  test_role_matrix :create?, {
    "root-admin" => [ true, true ],
    "reseller-admin" => [ true, false ],
    "customer-admin" => [ false, false ],
    "no role" => [ false, false ]
  } do |target|
    Target.new(tenant_id: target)
  end

  test "a role failure or root-admin makes no hierarchy lookup" do
    assert_not PlanAssignmentPolicy.new(context_for("customer-admin"), Target.new(tenant_id: CUSTOMER_TENANT)).create?
    assert PlanAssignmentPolicy.new(context_for("root-admin"), Target.new(tenant_id: FOREIGN_TENANT)).create?
    assert_no_hierarchy_lookup
  end

  test "a session without tenant_id and without root-admin is denied without a lookup" do
    [ [ Roles::RESELLER_ADMIN ], [ Roles::CUSTOMER_ADMIN ], [] ].each do |roles|
      context = caller_with(roles: roles, tenant_id: nil)

      assert_not PlanAssignmentPolicy.new(context, Target.new(tenant_id: CUSTOMER_TENANT)).create?, roles.inspect
    end
    assert_no_hierarchy_lookup
  end

  test "a missing tenant is denied, also for root-admin" do
    assert_not PlanAssignmentPolicy.new(context_for("root-admin"), Target.new(tenant_id: nil)).create?
  end

  test "Pundit finds the policy for the target" do
    assert_instance_of PlanAssignmentPolicy,
      Pundit.policy!(context_for("root-admin"), Target.new(tenant_id: CUSTOMER_TENANT))
  end
end
