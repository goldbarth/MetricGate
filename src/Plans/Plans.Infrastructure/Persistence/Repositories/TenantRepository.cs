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
}
