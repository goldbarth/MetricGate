using Microsoft.EntityFrameworkCore;
using Usage.Application.Aggregation;
using Usage.Domain.Aggregation;
using Usage.Infrastructure.Persistence;

namespace Usage.Infrastructure.Aggregation;

internal sealed class UsageAggregationService(UsageDbContext dbContext) : IUsageAggregationService
{
    public async Task AggregatePeriodAsync(
        AggregationGranularity granularity,
        DateTimeOffset periodStart,
        CancellationToken ct = default)
    {
        var periodEnd = AggregationPeriod.Next(granularity, periodStart);
        var granularityValue = (int)granularity;
        var computedAt = DateTimeOffset.UtcNow;

        // Compute per-tenant counts for the period in a single statement and upsert.
        // ON CONFLICT makes recomputing a completed period idempotent: counts are
        // overwritten in place keyed by (TenantId, Granularity, Period). UsageEvents
        // is append-only, so a recompute of a completed period yields the same counts.
        await dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "UsageAggregates"
                ("Id", "TenantId", "Granularity", "Period", "TotalCalls", "AllowedCalls", "DeniedCalls", "ComputedAt")
            SELECT gen_random_uuid(), e."TenantId", {granularityValue}, {periodStart},
                   COUNT(*),
                   COUNT(*) FILTER (WHERE e."Allowed"),
                   COUNT(*) FILTER (WHERE NOT e."Allowed"),
                   {computedAt}
            FROM "UsageEvents" e
            WHERE e."Timestamp" >= {periodStart} AND e."Timestamp" < {periodEnd}
            GROUP BY e."TenantId"
            ON CONFLICT ("TenantId", "Granularity", "Period")
            DO UPDATE SET
                "TotalCalls" = EXCLUDED."TotalCalls",
                "AllowedCalls" = EXCLUDED."AllowedCalls",
                "DeniedCalls" = EXCLUDED."DeniedCalls",
                "ComputedAt" = EXCLUDED."ComputedAt"
            """,
            ct);
    }
}
