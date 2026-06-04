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

    /// <summary>
    /// Returns the subtree rooted at the given tenant (the tenant itself plus all descendants),
    /// ordered by name. Returns an empty list when the tenant does not exist.
    /// </summary>
    Task<IReadOnlyList<Tenant>> GetSubtreeAsync(TenantId root, CancellationToken ct = default);

    Task AddAsync(Tenant tenant, CancellationToken ct = default);

    Task DeleteAsync(TenantId id, CancellationToken ct = default);

    Task<bool> HasDescendantsAsync(TenantId id, CancellationToken ct = default);

    /// <summary>
    /// Begins a transaction, acquires a row-level lock (SELECT … FOR UPDATE),
    /// and returns the tenant. The caller must call <see cref="CommitMoveAsync"/>
    /// to persist changes and release the lock.
    /// Returns null when the tenant does not exist.
    /// </summary>
    Task<Tenant?> FindAndLockForUpdateAsync(TenantId id, CancellationToken ct = default);

    /// <summary>
    /// Persists all tracked changes and commits the open transaction started by
    /// <see cref="FindAndLockForUpdateAsync"/>.
    /// </summary>
    Task CommitMoveAsync(CancellationToken ct = default);
}
