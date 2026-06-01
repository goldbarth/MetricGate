using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Usage.Application.Aggregation;

namespace Usage.Infrastructure.Aggregation;

/// <summary>
/// Periodically rolls up usage events into <c>UsageAggregates</c>. On each run it
/// recomputes the most recently completed periods per configured grain; a short
/// interval keeps a completed period's aggregate fresh within minutes of its end,
/// and the recompute is idempotent so re-runs are safe.
/// </summary>
public sealed class UsageAggregationWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<AggregationOptions> options,
    ILogger<UsageAggregationWorker> logger) : BackgroundService
{
    private readonly AggregationOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(5, _options.CheckIntervalSeconds));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Usage aggregation run failed; retrying next interval.");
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

    private async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IUsageAggregationService>();
        var now = DateTimeOffset.UtcNow;

        foreach (var granularity in _options.Granularities)
        {
            foreach (var periodStart in AggregationPeriod.RecentCompleted(granularity, now, _options.LookbackPeriods))
                await service.AggregatePeriodAsync(granularity, periodStart, ct);
        }
    }
}
