using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Enforcement.Application.Messaging;

public sealed class UsageEventOutboxWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<UsageEventOutboxWorker> logger) : BackgroundService
{
    private const int BatchSize = 100;
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var publisher = scope.ServiceProvider.GetRequiredService<UsageEventOutboxPublisher>();
                await publisher.ProcessBatchAsync(BatchSize, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Usage event outbox drain cycle failed");
            }

            await Task.Delay(PollingInterval, stoppingToken);
        }
    }
}
