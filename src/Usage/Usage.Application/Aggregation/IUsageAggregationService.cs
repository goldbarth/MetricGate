using Usage.Domain.Aggregation;

namespace Usage.Application.Aggregation;

/// <summary>
/// Computes and persists usage aggregates for a single completed period.
/// </summary>
public interface IUsageAggregationService
{
    /// <summary>
    /// Aggregates all usage events in the period starting at <paramref name="periodStart"/>
    /// for the given grain and upserts one row per tenant. Idempotent: recomputing a
    /// completed period overwrites its counts and yields the same result.
    /// </summary>
    Task AggregatePeriodAsync(
        AggregationGranularity granularity,
        DateTimeOffset periodStart,
        CancellationToken ct = default);
}
