namespace Plans.Domain.Tenants;

public interface ITenantRepository
{
    /// <summary>
    /// Returns ancestor chain from root down to the given tenant (inclusive), ordered root-first.
    /// Returns empty list when tenant does not exist.
    /// </summary>
    Task<IReadOnlyList<TenantId>> GetAncestorChainAsync(TenantId id, CancellationToken ct = default);
}
