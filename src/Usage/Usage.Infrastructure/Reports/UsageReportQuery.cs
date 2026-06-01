using Microsoft.EntityFrameworkCore;
using Usage.Application.Hierarchy;
using Usage.Application.Reports;
using Usage.Contracts.Reports;
using Usage.Domain.Aggregation;
using Usage.Infrastructure.Persistence;

namespace Usage.Infrastructure.Reports;

internal sealed class UsageReportQuery(UsageDbContext dbContext, ITenantHierarchyQuery hierarchy)
    : IUsageReportQuery
{
    public async Task<UsageReportResponse> GetSubtreeReportAsync(
        Guid rootTenantId,
        AggregationGranularity granularity,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DateTimeOffset? cursor,
        int pageSize,
        CancellationToken ct = default)
    {
        var subtree = await hierarchy.GetSubtreeAsync(rootTenantId, ct);
        var tenantIds = subtree.Select(t => t.TenantId).ToArray();
        if (tenantIds.Length == 0)
            return new UsageReportResponse([], null);

        var query = dbContext.UsageAggregates
            .Where(a => a.Granularity == granularity && tenantIds.Contains(a.TenantId));

        if (from is { } fromBound)
            query = query.Where(a => a.Period >= fromBound);
        if (to is { } toBound)
            query = query.Where(a => a.Period < toBound);
        if (cursor is { } cursorBound)
            query = query.Where(a => a.Period > cursorBound);

        var items = await query
            .GroupBy(a => a.Period)
            .OrderBy(g => g.Key)
            .Select(g => new UsageReportItem(
                g.Key,
                g.Sum(x => x.TotalCalls),
                g.Sum(x => x.AllowedCalls),
                g.Sum(x => x.DeniedCalls)))
            .Take(pageSize)
            .ToListAsync(ct);

        // A full page implies there may be more; surface the last period as the cursor.
        var nextCursor = items.Count == pageSize ? items[^1].Period : (DateTimeOffset?)null;
        return new UsageReportResponse(items, nextCursor);
    }
}
