using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plans.Domain.Outbox;

namespace Plans.Application.Messaging;

public sealed class OutboxPublisherWorker(
    IServiceScopeFactory scopeFactory,
    IKafkaProducer producer,
    IOptions<KafkaOptions> kafkaOptions,
    ILogger<OutboxPublisherWorker> logger) : BackgroundService
{
    private const int BatchSize = 50;
    private const int MaxRetries = 3;
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryBaseDelay = TimeSpan.FromMilliseconds(500);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await ProcessBatchAsync(stoppingToken);
            await Task.Delay(PollingInterval, stoppingToken);
        }
    }

    private async Task ProcessBatchAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var outboxRepository = scope.ServiceProvider.GetRequiredService<IOutboxRepository>();

        IReadOnlyList<OutboxEntry> entries;
        try
        {
            entries = await outboxRepository.LockAndGetPendingAsync(BatchSize, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to lock outbox entries");
            return;
        }

        if (entries.Count == 0) return;

        var topic = kafkaOptions.Value.PlansChangesTopic;

        foreach (var entry in entries)
        {
            var published = await TryPublishWithRetryAsync(topic, entry, ct);
            if (published)
            {
                entry.MarkDone(DateTimeOffset.UtcNow);
            }
            else
            {
                logger.LogWarning(
                    "Failed to publish outbox entry {EntryId} ({EventType}) after {MaxRetries} attempts",
                    entry.Id, entry.EventType, MaxRetries);
            }
        }

        await outboxRepository.SaveChangesAsync(ct);
    }

    private async Task<bool> TryPublishWithRetryAsync(string topic, OutboxEntry entry, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxRetries; attempt++)
        {
            try
            {
                await producer.PublishAsync(topic, entry.PartitionKey, entry.Payload, ct);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex,
                    "Kafka publish attempt {Attempt}/{MaxRetries} failed for entry {EntryId}",
                    attempt, MaxRetries, entry.Id);

                if (attempt < MaxRetries)
                    await Task.Delay(RetryBaseDelay * attempt, ct);
            }
        }

        return false;
    }
}
