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
        if (!SubtreeContainment.Contains(hierarchy, callerRoot, requestedRoot))
            return null;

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
