using Bff.Auth;

namespace Bff.Plans;

/// <summary>
/// The read path's application of the shared containment rule (ADR-013). A pure function: given the
/// caller's fetched hierarchy, it returns the subtree rooted at the requested node when that node
/// lies within the caller's subtree, or <c>null</c> when it does not (which the endpoint turns into a
/// 403). It applies <see cref="SubtreeContainment"/> — it does not re-define containment — and has
/// no transport or side-effect concerns, so the "read does not serve foreign subtrees" rule is
/// unit-testable without the HTTP pipeline.
/// </summary>
public static class SubtreeScope
{
    public static IReadOnlyList<TenantNode>? Scoped(
        IReadOnlyList<TenantNode> hierarchy,
        Guid callerRoot,
        Guid requestedRoot)
    {
        // Re-rooting at a different node requires that node to be within the caller's subtree;
        // otherwise it is a cross-tenant read (null → 403). Reading the caller's own root needs no
        // containment check — it is theirs by definition.
        if (requestedRoot != callerRoot && !SubtreeContainment.Contains(hierarchy, callerRoot, requestedRoot))
            return null;

        // The requested root may be absent from the fetched data — e.g. the caller's own tenant is
        // not provisioned in Plans, so the hierarchy is empty. That is an empty subtree, not an error
        // and not a 403; serve nothing rather than dereferencing a missing root node.
        if (hierarchy.All(n => n.Id != requestedRoot))
            return [];

        return RootedAt(hierarchy, requestedRoot);
    }

    // The subtree rooted at 'root' from the caller-subtree node set, walked by ParentId adjacency.
    private static List<TenantNode> RootedAt(IReadOnlyList<TenantNode> nodes, Guid root)
    {
        var childrenByParent = nodes
            .Where(n => n.ParentId is not null)
            .ToLookup(n => n.ParentId!.Value);

        var result = new List<TenantNode> { nodes.First(n => n.Id == root) };
        var queue = new Queue<Guid>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            foreach (var child in childrenByParent[queue.Dequeue()])
            {
                result.Add(child);
                queue.Enqueue(child.Id);
            }
        }

        return result;
    }
}
