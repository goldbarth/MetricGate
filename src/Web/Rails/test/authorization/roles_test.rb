require "test_helper"

# Role sets must stay identical to Bff.Auth.Roles.
class RolesTest < ActiveSupport::TestCase
  test "role sets equal the Bff.Auth.Roles arrays" do
    assert_equal %w[root-admin], Roles::ROOT_ADMIN_ONLY
    assert_equal %w[root-admin reseller-admin customer-admin], Roles::TENANT_ADMIN
    assert_equal %w[root-admin reseller-admin], Roles::RESELLER_OR_ABOVE
  end

  test "role sets are frozen" do
    [ Roles::ROOT_ADMIN_ONLY, Roles::TENANT_ADMIN, Roles::RESELLER_OR_ABOVE ].each do |roles|
      assert_predicate roles, :frozen?
      roles.each { |role| assert_predicate role, :frozen? }
    end
  end
end
