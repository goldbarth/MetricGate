using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Usage.Application.Hierarchy;
using Usage.Contracts.PlansChanges;
using Usage.Infrastructure.Persistence;

namespace Usage.Infrastructure.Hierarchy;

internal sealed class TenantHierarchyProjection(
    UsageDbContext dbContext,
    ILogger<TenantHierarchyProjection> logger) : ITenantHierarchyProjection
{
    public Task ApplyCreatedAsync(TenantCreatedMessage message, CancellationToken ct = default) =>
        // Upsert keeps a redelivered create idempotent.
        dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "TenantHierarchyReadModel" ("TenantId", "ParentId", "TenantType", "Name", "UpdatedAt")
            VALUES ({message.TenantId}, {message.ParentTenantId}, {message.TenantType}, {message.Name}, {message.CreatedAt})
            ON CONFLICT ("TenantId") DO UPDATE SET
                "ParentId" = EXCLUDED."ParentId",
                "TenantType" = EXCLUDED."TenantType",
                "Name" = EXCLUDED."Name",
                "UpdatedAt" = EXCLUDED."UpdatedAt"
            """,
            ct);

    public async Task ApplyHierarchyChangedAsync(TenantHierarchyChangedMessage message, CancellationToken ct = default)
    {
        var rows = await dbContext.Database.ExecuteSqlAsync(
            $"""
            UPDATE "TenantHierarchyReadModel"
            SET "ParentId" = {message.NewParentTenantId}, "UpdatedAt" = {message.ChangedAt}
            WHERE "TenantId" = {message.TenantId}
            """,
            ct);

        if (rows == 0)
        {
            logger.LogInformation(
                "Hierarchy change for unknown tenant {TenantId} ignored (no read-model row).",
                message.TenantId);
        }
    }

    public Task ApplyDeletedAsync(TenantDeletedMessage message, CancellationToken ct = default) =>
        // Idempotent: deleting an absent row affects zero rows.
        dbContext.Database.ExecuteSqlAsync(
            $"""DELETE FROM "TenantHierarchyReadModel" WHERE "TenantId" = {message.TenantId}""",
            ct);
}
