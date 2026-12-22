require "test_helper"

class TenantPolicyTest < ActiveSupport::TestCase
  include PolicyTestHelpers

  POLICY = TenantPolicy
  Target = TenantPolicy::Target

  # Subtree read: no role gate (BFF GET /api/subtree), containment only; root-admin bypasses it.
  test_role_matrix :show?, {
    "root-admin" => [ true, true ],
    "reseller-admin" => [ true, false ],
    "customer-admin" => [ true, false ],
    "no role" => [ true, false ]
  } do |target|
    Target.new(id: target)
  end

  # ResellerOrAbove + parent in subtree.
  test_role_matrix :create?, {
    "root-admin" => [ true, true ],
    "reseller-admin" => [ true, false ],
    "customer-admin" => [ false, false ],
    "no role" => [ false, false ]
  } do |target|
    Target.new(parent_id: target)
  end

  # ResellerOrAbove + tenant in subtree (new parent in subtree).
  test_role_matrix :move?, {
    "root-admin" => [ true, true ],
    "reseller-admin" => [ true, false ],
    "customer-admin" => [ false, false ],
    "no role" => [ false, false ]
  }, label: "target is the moved tenant" do |target|
    Target.new(id: target, parent_id: RESELLER_TENANT)
  end

  # ResellerOrAbove + new parent in subtree (tenant in subtree).
  test_role_matrix :move?, {
    "root-admin" => [ true, true ],
    "reseller-admin" => [ true, false ],
    "customer-admin" => [ false, false ],
    "no role" => [ false, false ]
  }, label: "target is the new parent" do |target|
    Target.new(id: CUSTOMER_TENANT, parent_id: target)
  end

  test "show? of the caller's own tenant needs no hierarchy lookup" do
    assert TenantPolicy.new(context_for("reseller-admin"), Target.new(id: RESELLER_TENANT)).show?
    assert_no_hierarchy_lookup
  end

  test "move? denies a move of a foreign tenant under an own parent and the reverse" do
    reseller = context_for("reseller-admin")

    assert_not TenantPolicy.new(reseller, Target.new(id: FOREIGN_TENANT, parent_id: CUSTOMER_TENANT)).move?
    assert_not TenantPolicy.new(reseller, Target.new(id: CUSTOMER_TENANT, parent_id: FOREIGN_TENANT)).move?
  end

  test "a role failure makes no hierarchy lookup" do
    assert_not TenantPolicy.new(context_for("customer-admin"), Target.new(parent_id: CUSTOMER_TENANT)).create?
    assert_not TenantPolicy.new(context_for("no role"), Target.new(id: CUSTOMER_TENANT, parent_id: RESELLER_TENANT)).move?
    assert_no_hierarchy_lookup
  end

  test "root-admin bypasses containment without a hierarchy lookup" do
    root = context_for("root-admin")

    assert TenantPolicy.new(root, Target.new(parent_id: FOREIGN_TENANT)).create?
    assert TenantPolicy.new(root, Target.new(id: FOREIGN_TENANT, parent_id: CUSTOMER_TENANT)).move?
    assert_no_hierarchy_lookup
  end

  # The BFF's root-admin carries a tenant_id claim (AdminAuthorizationServiceTests.RootAdmin_Bypasses_SubtreeCheck).
  test "root-admin with a tenant_id bypasses containment without a hierarchy lookup" do
    root = caller_with(roles: [ Roles::ROOT_ADMIN ], tenant_id: RESELLER_TENANT)

    assert TenantPolicy.new(root, Target.new(parent_id: FOREIGN_TENANT)).create?
    assert TenantPolicy.new(root, Target.new(id: FOREIGN_TENANT, parent_id: FOREIGN_TENANT)).move?
    assert_no_hierarchy_lookup
  end

  test "a session without tenant_id and without root-admin is denied every action without a lookup" do
    [ [ Roles::RESELLER_ADMIN ], [ Roles::CUSTOMER_ADMIN ], [] ].each do |roles|
      context = caller_with(roles: roles, tenant_id: nil)

      assert_not TenantPolicy.new(context, Target.new(id: CUSTOMER_TENANT)).show?, roles.inspect
      assert_not TenantPolicy.new(context, Target.new(parent_id: CUSTOMER_TENANT)).create?, roles.inspect
      assert_not TenantPolicy.new(context, Target.new(id: CUSTOMER_TENANT, parent_id: RESELLER_TENANT)).move?, roles.inspect
    end
    assert_no_hierarchy_lookup
  end

  test "a tenant_id that is not a UUID counts as none and is never looked up" do
    context = caller_with(roles: [ Roles::RESELLER_ADMIN ], tenant_id: "../plans")

    assert_not TenantPolicy.new(context, Target.new(id: "../plans")).show?
    assert_not TenantPolicy.new(context, Target.new(parent_id: CUSTOMER_TENANT)).create?
    assert_no_hierarchy_lookup
  end

  test "a missing target is denied, also for root-admin" do
    root = context_for("root-admin")

    assert_not TenantPolicy.new(root, Target.new).show?
    assert_not TenantPolicy.new(root, Target.new).create?
    assert_not TenantPolicy.new(root, Target.new(id: CUSTOMER_TENANT)).move?
    assert_not TenantPolicy.new(root, Target.new(parent_id: CUSTOMER_TENANT)).move?
  end

  test "the caller's subtree is resolved once per authorization context" do
    reseller = context_for("reseller-admin")

    TenantPolicy.new(reseller, Target.new(id: CUSTOMER_TENANT, parent_id: RESELLER_TENANT)).move?
    TenantPolicy.new(reseller, Target.new(parent_id: FOREIGN_TENANT)).create?

    assert_equal [ RESELLER_TENANT ], resolver.lookups
  end

  test "Pundit finds the policy for the target" do
    assert_instance_of TenantPolicy, Pundit.policy!(context_for("root-admin"), Target.new(id: CUSTOMER_TENANT))
  end
end
