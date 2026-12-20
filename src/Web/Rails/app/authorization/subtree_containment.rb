# The single definition of "is this tenant within that subtree" for the Rails frontend, ported with
# test parity from Bff.Auth.SubtreeContainment (plan decision 1: Rails is the trust anchor). A pure
# function over adjacency data: no HTTP, no I/O, no global state, no notion of read vs mutation. The
# target is contained iff root is the target itself or one of its ancestors. Read and mutation paths
# apply this same rule on independently fetched hierarchy data (ADR-013).
#
# The hierarchy is a collection of tenant value objects responding to #id and #parent_id.
module SubtreeContainment
  module_function

  # True if target is root or a descendant of root, per the adjacency in hierarchy.
  #
  # Malformed input is denied: a target absent from the hierarchy, duplicate ids, or a cycle in the
  # target's parent chain all yield false. The walk is bounded by the visited set, so it terminates.
  def contains?(target:, root:, hierarchy:)
    parent_by_id = index_parents(hierarchy)
    return false if parent_by_id.nil?

    # The target must actually be present in the hierarchy. Without this, an absent target equal to
    # root (e.g. an empty hierarchy when the caller's own tenant does not exist in Plans) would be
    # reported as contained: a false positive in the authorization predicate.
    return false unless parent_by_id.key?(target)

    ancestors = ancestors_of(target, parent_by_id)
    return false if ancestors.nil?

    target == root || ancestors.include?(root)
  end

  # Maps id => parent_id; nil if an id occurs twice (the reference throws on duplicate keys).
  def index_parents(hierarchy)
    hierarchy.each_with_object({}) do |node, parent_by_id|
      return nil if parent_by_id.key?(node.id)

      parent_by_id[node.id] = node.parent_id
    end
  end

  # The parent chain of target up to the top-most known node; nil if the chain is cyclic.
  def ancestors_of(target, parent_by_id)
    visited = [ target ]
    current = target
    while (parent = parent_by_id[current])
      return nil if visited.include?(parent)

      visited << parent
      current = parent
    end
    visited.drop(1)
  end

  private_class_method :index_parents, :ancestors_of
end
