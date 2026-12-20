require "test_helper"
require "timeout"

# Exhaustive tests for the subtree rule, mirroring Tests.Bff.Unit/Auth/SubtreeContainmentTests.
class SubtreeContainmentTest < ActiveSupport::TestCase
  TenantNode = Data.define(:id, :parent_id)

  # A fixed multi-level hierarchy plus a second, foreign tree:
  #
  #   root
  #   ├── reseller-a
  #   │   ├── customer-a1
  #   │   │   └── sub-a1x        (deepest)
  #   │   └── customer-a2
  #   └── reseller-b
  #       └── customer-b1
  #
  #   foreign-root
  #   └── foreign-child
  HIERARCHY = [
    TenantNode.new(id: "root", parent_id: nil),
    TenantNode.new(id: "reseller-a", parent_id: "root"),
    TenantNode.new(id: "customer-a1", parent_id: "reseller-a"),
    TenantNode.new(id: "sub-a1x", parent_id: "customer-a1"),
    TenantNode.new(id: "customer-a2", parent_id: "reseller-a"),
    TenantNode.new(id: "reseller-b", parent_id: "root"),
    TenantNode.new(id: "customer-b1", parent_id: "reseller-b"),
    TenantNode.new(id: "foreign-root", parent_id: nil),
    TenantNode.new(id: "foreign-child", parent_id: "foreign-root")
  ].freeze

  CASES = [
    # [description, root, target, expected]
    [ "self", "reseller-a", "reseller-a", true ],
    [ "self at the top", "root", "root", true ],
    [ "direct child", "reseller-a", "customer-a1", true ],
    [ "deepest descendant", "reseller-a", "sub-a1x", true ],
    [ "deepest descendant from the top", "root", "sub-a1x", true ],
    [ "sibling outside", "reseller-a", "reseller-b", false ],
    [ "sibling's descendant outside", "reseller-a", "customer-b1", false ],
    [ "sibling outside at leaf level", "customer-a1", "customer-a2", false ],
    [ "ancestor outside", "reseller-a", "root", false ],
    [ "direct parent outside", "sub-a1x", "customer-a1", false ],
    [ "foreign tree root", "root", "foreign-root", false ],
    [ "foreign tree child", "reseller-a", "foreign-child", false ],
    [ "own tree from the foreign root", "foreign-root", "customer-a1", false ]
  ].freeze

  CASES.each do |description, root, target, expected|
    test "#{description}: #{target} within #{root} is #{expected}" do
      assert_equal expected, SubtreeContainment.contains?(target: target, root: root, hierarchy: HIERARCHY)
    end
  end

  test "target absent from the hierarchy is not contained" do
    assert_not SubtreeContainment.contains?(target: "unknown", root: "root", hierarchy: HIERARCHY)
  end

  test "target absent from the hierarchy is not contained even when it equals root" do
    assert_not SubtreeContainment.contains?(target: "unknown", root: "unknown", hierarchy: HIERARCHY)
  end

  test "empty hierarchy with target equal to root is not contained" do
    assert_not SubtreeContainment.contains?(target: "root", root: "root", hierarchy: [])
  end

  # Same as the reference: only the target must be present; the walk follows parent_id references
  # and stops at the first id without an entry.
  test "target whose parent has no entry is contained in itself and in its referenced parent only" do
    orphan = [ TenantNode.new(id: "orphan", parent_id: "missing") ]

    assert SubtreeContainment.contains?(target: "orphan", root: "orphan", hierarchy: orphan)
    assert SubtreeContainment.contains?(target: "orphan", root: "missing", hierarchy: orphan)
    assert_not SubtreeContainment.contains?(target: "orphan", root: "root", hierarchy: orphan)
  end

  CYCLIC = [
    TenantNode.new(id: "root", parent_id: nil),
    TenantNode.new(id: "cycle-a", parent_id: "cycle-b"),
    TenantNode.new(id: "cycle-b", parent_id: "cycle-c"),
    TenantNode.new(id: "cycle-c", parent_id: "cycle-a"),
    TenantNode.new(id: "below-cycle", parent_id: "cycle-a"),
    TenantNode.new(id: "self-loop", parent_id: "self-loop")
  ].freeze

  [
    [ "cycle not reaching root", "root", "cycle-a" ],
    [ "root inside the cycle", "cycle-c", "cycle-a" ],
    [ "target equal to root inside the cycle", "cycle-a", "cycle-a" ],
    [ "target below the cycle", "cycle-b", "below-cycle" ],
    [ "self-referencing parent", "self-loop", "self-loop" ]
  ].each do |description, root, target|
    test "cyclic parent references terminate and are not contained: #{description}" do
      result = Timeout.timeout(1) do
        SubtreeContainment.contains?(target: target, root: root, hierarchy: CYCLIC)
      end

      assert_equal false, result
    end
  end

  test "duplicate tenant ids are malformed and not contained" do
    duplicated = HIERARCHY + [ TenantNode.new(id: "customer-a1", parent_id: "reseller-b") ]

    assert_not SubtreeContainment.contains?(target: "customer-a1", root: "reseller-a", hierarchy: duplicated)
    assert_not SubtreeContainment.contains?(target: "customer-a1", root: "reseller-b", hierarchy: duplicated)
  end

  test "has no dependency on Faraday, controllers or session" do
    source = Rails.root.join("app/authorization/subtree_containment.rb").read

    %w[Faraday ServiceClient Controller session Current].each do |forbidden|
      assert_no_match(/#{forbidden}/, source, "subtree_containment.rb must not reference #{forbidden}")
    end
  end
end
