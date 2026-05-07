namespace Plans.Domain.Tenants;

public interface ITenantRepository
{
    /// <summary>
    /// Returns ancestor chain from root down to the given tenant (inclusive), ordered root-first.
    /// Returns empty list when tenant does not exist.
    /// </summary>
    Task<IReadOnlyList<TenantId>> GetAncestorChainAsync(TenantId id, CancellationToken ct = default);

    Task<Tenant?> FindAsync(TenantId id, CancellationToken ct = default);

    Task<IReadOnlyList<Tenant>> ListAsync(TenantId? parentId, CancellationToken ct = default);

    Task AddAsync(Tenant tenant, CancellationToken ct = default);

    Task DeleteAsync(TenantId id, CancellationToken ct = default);

    Task<bool> HasDescendantsAsync(TenantId id, CancellationToken ct = default);
}
