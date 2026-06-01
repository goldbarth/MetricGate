namespace Usage.Application.Partitioning;

/// <summary>
/// Configuration for the background worker that pre-creates monthly partitions.
/// </summary>
public sealed class PartitionMaintenanceOptions
{
    /// <summary>How many months beyond the current one to keep provisioned.</summary>
    public int MonthsAhead { get; init; } = 2;

    /// <summary>How often the worker re-checks that upcoming partitions exist.</summary>
    public int CheckIntervalHours { get; init; } = 24;
}
