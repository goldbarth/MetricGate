using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Usage.Application.Partitioning;

namespace Usage.Infrastructure.Persistence;

/// <summary>
/// Pre-creates the current and upcoming monthly <c>UsageEvents</c> partitions so
/// inserts never hit a missing partition. Runs once on startup and then on a fixed
/// interval. Does not detach or drop old partitions — archival is a deliberate
/// operation exposed via <see cref="IUsagePartitionManager.DetachPartitionAsync"/>.
/// </summary>
public sealed class PartitionMaintenanceWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<PartitionMaintenanceOptions> options,
    ILogger<PartitionMaintenanceWorker> logger) : BackgroundService
{
    private readonly PartitionMaintenanceOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromHours(Math.Max(1, _options.CheckIntervalHours));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await EnsureUpcomingPartitionsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Usage partition maintenance run failed; retrying next interval.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task EnsureUpcomingPartitionsAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<IUsagePartitionManager>();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var firstOfThisMonth = new DateOnly(today.Year, today.Month, 1);

        for (var i = 0; i <= _options.MonthsAhead; i++)
            await manager.EnsureMonthlyPartitionAsync(firstOfThisMonth.AddMonths(i), ct);

        logger.LogInformation(
            "Ensured usage-events partitions for the current month plus {MonthsAhead} ahead.",
            _options.MonthsAhead);
    }
}
