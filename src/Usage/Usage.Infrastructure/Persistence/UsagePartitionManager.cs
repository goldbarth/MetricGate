using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Usage.Application.Partitioning;

namespace Usage.Infrastructure.Persistence;

internal sealed class UsagePartitionManager(UsageDbContext dbContext, ILogger<UsagePartitionManager> logger)
    : IUsagePartitionManager
{
    public async Task EnsureMonthlyPartitionAsync(DateOnly month, CancellationToken ct = default)
    {
        var firstOfMonth = new DateOnly(month.Year, month.Month, 1);

        // Delegates to the SQL helper created by the AddUsageEvents migration,
        // which creates the partition only if it is missing.
        await dbContext.Database.ExecuteSqlAsync(
            $"SELECT ensure_usage_events_partition({firstOfMonth})", ct);
    }

    public async Task DetachPartitionAsync(DateOnly month, CancellationToken ct = default)
    {
        // The partition name is derived solely from the numeric year/month, so it is
        // safe to interpolate into the identifier (no injection surface). It matches
        // the naming used by ensure_usage_events_partition.
        var partitionName = PartitionName(month);

        await dbContext.Database.ExecuteSqlRawAsync(
            $"ALTER TABLE \"UsageEvents\" DETACH PARTITION \"{partitionName}\"", ct);

        logger.LogInformation(
            "Detached usage-events partition {Partition} for archival.", partitionName);
    }

    private static string PartitionName(DateOnly month) =>
        $"UsageEvents_y{month.Year:D4}m{month.Month:D2}";
}
