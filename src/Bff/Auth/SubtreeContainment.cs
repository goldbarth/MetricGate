using Bff.Plans;

namespace Bff.Auth;

/// <summary>
/// The single definition of "is this tenant within that subtree" for the BFF (#176a). A pure function
/// over adjacency data — no HTTP, no side effects, no notion of read vs mutation. It encodes the V1
/// rule (Plans <c>TenantSubtreeAuthorizationHandler</c>): the target is contained iff <paramref name="root"/>
/// is the target itself or one of its ancestors. Both the read path (#174) and the admin authorization
/// check (#176a) apply this same rule on independently fetched hierarchy data (ADR-012).
/// </summary>
public static class SubtreeContainment
{
    /// <summary>True if <paramref name="target"/> is <paramref name="root"/> or a descendant of it, per the adjacency in <paramref name="hierarchy"/>.</summary>
    public static bool Contains(IReadOnlyList<TenantNode> hierarchy, Guid root, Guid target)
    {
        var parentById = hierarchy.ToDictionary(n => n.Id, n => n.ParentId);

        // The target must actually be present in the hierarchy. Without this, an absent target equal
        // to root (e.g. an empty hierarchy when the caller's own tenant does not exist in Plans) would
        // be reported as contained — a false positive in the authorization predicate.
        if (!parentById.ContainsKey(target))
            return false;

        if (target == root)
            return true;

        // Walk from the target up its parent chain; if it reaches root, target lies within the subtree.
        var current = target;
        while (parentById.TryGetValue(current, out var parent) && parent is { } parentId)
        {
            if (parentId == root)
                return true;
            current = parentId;
        }

        return false;
    }
}
