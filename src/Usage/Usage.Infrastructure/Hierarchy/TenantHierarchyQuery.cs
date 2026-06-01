using Microsoft.EntityFrameworkCore;
using Usage.Application.Hierarchy;
using Usage.Domain.Hierarchy;
using Usage.Infrastructure.Persistence;

namespace Usage.Infrastructure.Hierarchy;

internal sealed class TenantHierarchyQuery(UsageDbContext dbContext) : ITenantHierarchyQuery
{
    public async Task<IReadOnlyList<TenantHierarchyReadModel>> GetSubtreeAsync(
        Guid rootTenantId, CancellationToken ct = default)
    {
        // Recursive walk down the parent links from the root, served by the
        // IX_TenantHierarchyReadModel_ParentId index.
        return await dbContext.TenantHierarchy
            .FromSql(
                $"""
                WITH RECURSIVE subtree AS (
                    SELECT * FROM "TenantHierarchyReadModel" WHERE "TenantId" = {rootTenantId}
                    UNION ALL
                    SELECT t.* FROM "TenantHierarchyReadModel" t
                    JOIN subtree s ON t."ParentId" = s."TenantId"
                )
                SELECT * FROM subtree
                """)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task<bool> IsAncestorOrSelfAsync(
        Guid candidateAncestorId, Guid tenantId, CancellationToken ct = default)
    {
        // Walk up the parent links from the tenant; the candidate is authorized if it
        // appears in that chain (which includes the tenant itself). Bounded by depth.
        return await dbContext.Database
            .SqlQuery<Guid>(
                $"""
                WITH RECURSIVE ancestors AS (
                    SELECT "TenantId", "ParentId" FROM "TenantHierarchyReadModel" WHERE "TenantId" = {tenantId}
                    UNION ALL
                    SELECT t."TenantId", t."ParentId" FROM "TenantHierarchyReadModel" t
                    JOIN ancestors a ON t."TenantId" = a."ParentId"
                )
                SELECT "TenantId" AS "Value" FROM ancestors WHERE "TenantId" = {candidateAncestorId}
                """)
            .AnyAsync(ct);
    }
}
