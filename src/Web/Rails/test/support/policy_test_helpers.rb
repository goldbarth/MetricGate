# Callers and a hierarchy for the policy unit tests. The resolver returns the caller's subtree as Plans
# would, so a foreign tenant is simply absent from it, and it records every lookup.
#
#   reseller (RESELLER_TENANT)          foreign (FOREIGN_TENANT, another reseller's tree)
#   └── customer (CUSTOMER_TENANT)
module PolicyTestHelpers
  RESELLER_TENANT = "00000000-0000-0000-0000-000000000001".freeze
  CUSTOMER_TENANT = "00000000-0000-0000-0000-000000000002".freeze
  FOREIGN_TENANT = "00000000-0000-0000-0000-000000000009".freeze

  Node = Data.define(:id, :parent_id)

  SUBTREES = {
    RESELLER_TENANT => [ Node.new(id: RESELLER_TENANT, parent_id: nil), Node.new(id: CUSTOMER_TENANT, parent_id: RESELLER_TENANT) ],
    CUSTOMER_TENANT => [ Node.new(id: CUSTOMER_TENANT, parent_id: RESELLER_TENANT) ]
  }.freeze

  # In-subtree and out-of-subtree targets, seen from RESELLER_TENANT.
  IN_SUBTREE = CUSTOMER_TENANT
  OUT_OF_SUBTREE = FOREIGN_TENANT

  # The roles every policy is tested with. root-admin has no tenant_id, as in the realm seed; the other
  # callers share RESELLER_TENANT, so the same targets are in and out of subtree for every role and a
  # difference in outcome comes from the role gate alone.
  ROLES = {
    "root-admin" => { roles: [ Roles::ROOT_ADMIN ], tenant_id: nil },
    "reseller-admin" => { roles: [ Roles::RESELLER_ADMIN ], tenant_id: RESELLER_TENANT },
    "customer-admin" => { roles: [ Roles::CUSTOMER_ADMIN ], tenant_id: RESELLER_TENANT },
    "no role" => { roles: [], tenant_id: RESELLER_TENANT }
  }.freeze

  class RecordingResolver
    attr_reader :lookups

    def initialize
      @lookups = []
    end

    def subtree(tenant_id)
      @lookups << tenant_id
      SUBTREES.fetch(tenant_id, []).freeze
    end
  end

  def self.included(base)
    base.extend(ClassMethods)
  end

  module ClassMethods
    # One test per role and target: expected maps each role in ROLES to
    # [result for an in-subtree target, result for an out-of-subtree target]; the block builds the
    # record for a target tenant id. The test class defines POLICY. label tells apart several matrices
    # for one query.
    def test_role_matrix(query, expected, label: nil, &build_record)
      name = label ? "#{query} (#{label})" : query.to_s

      test "#{name} matrix covers every role" do
        assert_equal ROLES.keys.sort, expected.keys.sort
      end

      expected.each do |role, (in_subtree, out_of_subtree)|
        { "in-subtree" => [ IN_SUBTREE, in_subtree ], "out-of-subtree" => [ OUT_OF_SUBTREE, out_of_subtree ] }
          .each do |where, (target, result)|
            test "#{name} for #{role} on an #{where} target is #{result}" do
              policy = self.class::POLICY.new(context_for(role), build_record.call(target))

              assert_equal result, policy.public_send(query)
            end
          end
      end
    end
  end

  def resolver
    @resolver ||= RecordingResolver.new
  end

  def context_for(role_name)
    caller_with(**ROLES.fetch(role_name))
  end

  def caller_with(roles:, tenant_id:)
    identity = OidcIdentity.new(user_id: "user-1", roles: roles, tenant_id: tenant_id)
    AuthorizationContext.new(identity, resolver: resolver)
  end

  def assert_no_hierarchy_lookup
    assert_empty resolver.lookups, "the policy must not ask Plans for the hierarchy"
  end
end
