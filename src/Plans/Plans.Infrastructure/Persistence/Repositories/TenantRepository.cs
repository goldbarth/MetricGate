using Microsoft.EntityFrameworkCore;
using Plans.Domain.Tenants;

namespace Plans.Infrastructure.Persistence.Repositories;

internal sealed class TenantRepository(PlansDbContext db) : ITenantRepository
{
    public async Task<IReadOnlyList<TenantId>> GetAncestorChainAsync(
        TenantId id,
        CancellationToken ct = default)
    {
        var startId = id.Value;

        // Walk from 'id' upward to root; depth 0 = the tenant itself, higher = closer to root.
        // ORDER BY depth DESC yields root-first list.
        var guids = await db.Database.SqlQuery<Guid>($"""
            WITH RECURSIVE ancestors AS (
                SELECT "Id", "ParentId", 0 AS depth
                FROM "Tenants"
                WHERE "Id" = {startId}
                UNION ALL
                SELECT t."Id", t."ParentId", a.depth + 1
                FROM "Tenants" t
                INNER JOIN ancestors a ON t."Id" = a."ParentId"
            )
            SELECT "Id" AS "Value" FROM ancestors ORDER BY depth DESC
            """)
            .ToListAsync(ct);

        return guids.ConvertAll(g => new TenantId(g));
    }

    public Task<Tenant?> FindAsync(TenantId id, CancellationToken ct = default) =>
        db.Tenants.FindAsync([id], ct).AsTask();

    public async Task<IReadOnlyList<Tenant>> ListAsync(TenantId? parentId, CancellationToken ct = default)
    {
        var query = db.Tenants.AsQueryable();

        if (parentId.HasValue)
            query = query.Where(t => t.ParentId == parentId);

        return await query.OrderBy(t => t.Name).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Tenant>> GetSubtreeAsync(TenantId root, CancellationToken ct = default)
    {
        var rootId = root.Value;

        // Walk downward from 'root' to every descendant. The hierarchy is capped at three levels
        // under a root (TenantHierarchyService.MaxHierarchyDepth), so the result set is small.
        // Executed without further LINQ composition so EF runs the CTE as-is (no subquery wrap).
        return await db.Tenants
            .FromSqlInterpolated($"""
                WITH RECURSIVE subtree AS (
                    SELECT * FROM "Tenants" WHERE "Id" = {rootId}
                    UNION ALL
                    SELECT t.* FROM "Tenants" t
                    INNER JOIN subtree s ON t."ParentId" = s."Id"
                )
                SELECT * FROM subtree ORDER BY "Name"
                """)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task AddAsync(Tenant tenant, CancellationToken ct = default)
    {
        await db.Tenants.AddAsync(tenant, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(TenantId id, CancellationToken ct = default)
    {
        // Tracked delete (not ExecuteDelete) so it commits in the same SaveChanges
        // as a pending outbox entry — the transactional-outbox guarantee.
        var tenant = await db.Tenants.FindAsync([id], ct);
        if (tenant is null)
            return;

        db.Tenants.Remove(tenant);
        await db.SaveChangesAsync(ct);
    }

    public Task<bool> HasDescendantsAsync(TenantId id, CancellationToken ct = default) =>
        db.Tenants.AnyAsync(t => t.ParentId == id, ct);

    public async Task<Tenant?> FindAndLockForUpdateAsync(TenantId id, CancellationToken ct = default)
    {
        await db.Database.BeginTransactionAsync(ct);

        // SELECT … FOR UPDATE acquires a row-level lock; concurrent move attempts on the
        // same row will block until this transaction commits or rolls back.
        return await db.Tenants
            .FromSqlInterpolated($"""
                SELECT * FROM "Tenants" WHERE "Id" = {id.Value} FOR UPDATE
                """)
            .FirstOrDefaultAsync(ct);
    }

    public async Task CommitMoveAsync(CancellationToken ct = default)
    {
        await db.SaveChangesAsync(ct);
        await db.Database.CommitTransactionAsync(ct);
    }
}
