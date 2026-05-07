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

    public async Task AddAsync(Tenant tenant, CancellationToken ct = default)
    {
        await db.Tenants.AddAsync(tenant, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(TenantId id, CancellationToken ct = default)
    {
        await db.Tenants.Where(t => t.Id == id).ExecuteDeleteAsync(ct);
    }

    public Task<bool> HasDescendantsAsync(TenantId id, CancellationToken ct = default) =>
        db.Tenants.AnyAsync(t => t.ParentId == id, ct);
}
