using Usage.Contracts.Reports;
using Usage.Domain.Aggregation;

namespace Usage.Application.Reports;

/// <summary>
/// Builds usage reports by summing aggregates across a tenant's whole subtree.
/// </summary>
public interface IUsageReportQuery
{
    /// <summary>
    /// Returns one page of per-period usage, summed over <paramref name="rootTenantId"/>
    /// and all its descendants, for the given grain. Rows are ordered by period
    /// ascending; <paramref name="cursor"/> is the last period already seen (exclusive)
    /// for keyset pagination. <paramref name="from"/>/<paramref name="to"/> bound the
    /// period range (inclusive/exclusive) when supplied.
    /// </summary>
    Task<UsageReportResponse> GetSubtreeReportAsync(
        Guid rootTenantId,
        AggregationGranularity granularity,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DateTimeOffset? cursor,
        int pageSize,
        CancellationToken ct = default);
}
