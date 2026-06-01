using Usage.Domain.Aggregation;

namespace Usage.Application.Aggregation;

/// <summary>
/// Configuration for the usage aggregation worker.
/// </summary>
public sealed class AggregationOptions
{
    /// <summary>Grains to roll up on each run.</summary>
    public AggregationGranularity[] Granularities { get; init; } =
        [AggregationGranularity.Hourly, AggregationGranularity.Daily, AggregationGranularity.Monthly];

    /// <summary>
    /// How often the worker runs. A short interval keeps a completed period's
    /// aggregate fresh within minutes of its end.
    /// </summary>
    public int CheckIntervalSeconds { get; init; } = 60;

    /// <summary>
    /// How many recently-completed periods to (re)compute per grain on each run.
    /// Recomputation is idempotent, so a small lookback covers brief worker downtime
    /// without missing a period.
    /// </summary>
    public int LookbackPeriods { get; init; } = 2;
}
