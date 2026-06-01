namespace Usage.Application.Partitioning;

/// <summary>
/// Manages the monthly range partitions of the <c>UsageEvents</c> table.
/// </summary>
public interface IUsagePartitionManager
{
    /// <summary>
    /// Ensures the partition covering the month of <paramref name="month"/> exists.
    /// Idempotent — safe to call repeatedly for the same month.
    /// </summary>
    Task EnsureMonthlyPartitionAsync(DateOnly month, CancellationToken ct = default);

    /// <summary>
    /// Detaches the partition covering the month of <paramref name="month"/> from the
    /// parent table for archival. The detached table is left in place (not dropped),
    /// so its data can be exported or moved before disposal.
    /// </summary>
    Task DetachPartitionAsync(DateOnly month, CancellationToken ct = default);
}
