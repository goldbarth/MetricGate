namespace Usage.Domain.Aggregation;

/// <summary>
/// The time grain a <see cref="UsageAggregate"/> rolls up. Stored as its integer
/// value, so existing values must not be renumbered.
/// </summary>
public enum AggregationGranularity
{
    Hourly = 1,
    Daily = 2,
    Monthly = 3,
}
