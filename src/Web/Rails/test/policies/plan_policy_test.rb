require "test_helper"

class PlanPolicyTest < ActiveSupport::TestCase
  include PolicyTestHelpers

  POLICY = PlanPolicy
  Target = PlanPolicy::Target

  # TenantAdmin + owner in subtree.
  test_role_matrix :index?, {
    "root-admin" => [ true, true ],
    "reseller-admin" => [ true, false ],
    "customer-admin" => [ true, false ],
    "no role" => [ false, false ]
  } do |target|
    Target.new(owner_id: target)
  end

  # RootAdminOnly; the owner of the plan does not matter.
  %i[create? update?].each do |query|
    test_role_matrix query, {
      "root-admin" => [ true, true ],
      "reseller-admin" => [ false, false ],
      "customer-admin" => [ false, false ],
      "no role" => [ false, false ]
    } do |target|
      Target.new(owner_id: target)
    end

    test "#{query} is a role-only gate without a hierarchy lookup" do
      ROLES.each_key { |role| PlanPolicy.new(context_for(role), Target.new).public_send(query) }

      assert PlanPolicy.new(context_for("root-admin"), Target.new).public_send(query)
      assert_no_hierarchy_lookup
    end
  end

  test "index? without an owner is denied, also for root-admin" do
    assert_not PlanPolicy.new(context_for("root-admin"), Target.new).index?
    assert_not PlanPolicy.new(context_for("reseller-admin"), Target.new).index?
  end

  test "index? for a role failure or root-admin makes no hierarchy lookup" do
    assert_not PlanPolicy.new(context_for("no role"), Target.new(owner_id: CUSTOMER_TENANT)).index?
    assert PlanPolicy.new(context_for("root-admin"), Target.new(owner_id: FOREIGN_TENANT)).index?
    assert_no_hierarchy_lookup
  end

  test "index? for a session without tenant_id and without root-admin is denied without a lookup" do
    [ [ Roles::RESELLER_ADMIN ], [ Roles::CUSTOMER_ADMIN ], [] ].each do |roles|
      context = caller_with(roles: roles, tenant_id: nil)

      assert_not PlanPolicy.new(context, Target.new(owner_id: CUSTOMER_TENANT)).index?, roles.inspect
    end
    assert_no_hierarchy_lookup
  end

  test "Pundit finds the policy for the target" do
    assert_instance_of PlanPolicy, Pundit.policy!(context_for("root-admin"), Target.new)
  end
end
