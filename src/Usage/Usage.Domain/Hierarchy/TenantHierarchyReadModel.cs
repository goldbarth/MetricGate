namespace Usage.Domain.Hierarchy;

/// <summary>
/// Denormalized copy of a Plans tenant, maintained by the <c>plans.changes</c>
/// consumer. Stored as an adjacency list (each row points at its parent) so a
/// subtree is resolved with a recursive CTE over the indexed <see cref="ParentId"/>.
/// </summary>
public sealed class TenantHierarchyReadModel
{
    public Guid TenantId { get; }
    public Guid? ParentId { get; }
    public string TenantType { get; }
    public string Name { get; }

    /// <summary>When this row was last applied from a Plans event.</summary>
    public DateTimeOffset UpdatedAt { get; }

    public TenantHierarchyReadModel(
        Guid tenantId,
        Guid? parentId,
        string tenantType,
        string name,
        DateTimeOffset updatedAt)
    {
        TenantId = tenantId;
        ParentId = parentId;
        TenantType = tenantType;
        Name = name;
        UpdatedAt = updatedAt;
    }
}
