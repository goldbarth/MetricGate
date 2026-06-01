using Usage.Domain.Hierarchy;

namespace Usage.Application.Hierarchy;

/// <summary>
/// Read-side queries over the tenant hierarchy read model.
/// </summary>
public interface ITenantHierarchyQuery
{
    /// <summary>
    /// Returns the given tenant and all of its descendants (the whole subtree),
    /// resolved with a recursive walk over the parent links. Empty when the tenant
    /// is unknown to the read model.
    /// </summary>
    Task<IReadOnlyList<TenantHierarchyReadModel>> GetSubtreeAsync(
        Guid rootTenantId, CancellationToken ct = default);

    /// <summary>
    /// True when <paramref name="candidateAncestorId"/> is <paramref name="tenantId"/>
    /// itself or one of its ancestors — i.e. the candidate is allowed to read the
    /// tenant's subtree. Used for report authorization.
    /// </summary>
    Task<bool> IsAncestorOrSelfAsync(
        Guid candidateAncestorId, Guid tenantId, CancellationToken ct = default);
}
