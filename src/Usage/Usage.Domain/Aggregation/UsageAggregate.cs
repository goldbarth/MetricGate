namespace Usage.Domain.Aggregation;

/// <summary>
/// A rolled-up usage count for one tenant over one completed period at a given
/// <see cref="AggregationGranularity"/>. Recomputing a completed period is
/// idempotent: the (TenantId, Granularity, Period) triple is unique and the
/// aggregation worker overwrites the counts in place.
/// </summary>
public sealed class UsageAggregate
{
    public Guid Id { get; }
    public Guid TenantId { get; }
    public AggregationGranularity Granularity { get; }

    /// <summary>Start of the aggregated period (UTC), aligned to the granularity.</summary>
    public DateTimeOffset Period { get; }

    public long TotalCalls { get; }
    public long AllowedCalls { get; }
    public long DeniedCalls { get; }
    public DateTimeOffset ComputedAt { get; }

    public UsageAggregate(
        Guid id,
        Guid tenantId,
        AggregationGranularity granularity,
        DateTimeOffset period,
        long totalCalls,
        long allowedCalls,
        long deniedCalls,
        DateTimeOffset computedAt)
    {
        Id = id;
        TenantId = tenantId;
        Granularity = granularity;
        Period = period;
        TotalCalls = totalCalls;
        AllowedCalls = allowedCalls;
        DeniedCalls = deniedCalls;
        ComputedAt = computedAt;
    }
}
