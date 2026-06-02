using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plans.Domain.Outbox;

namespace Plans.Application.Messaging;

public sealed class OutboxPublisher(
    IOutboxRepository outboxRepository,
    IKafkaProducer producer,
    IOptions<KafkaOptions> kafkaOptions,
    ILogger<OutboxPublisher> logger)
{
    private const int MaxRetries = 3;
    private static readonly TimeSpan RetryBaseDelay = TimeSpan.FromMilliseconds(500);

    public async Task<int> ProcessBatchAsync(int batchSize, CancellationToken ct = default)
    {
        var entries = await outboxRepository.LockAndGetPendingAsync(batchSize, ct);
        if (entries.Count == 0) return 0;

        var topic = kafkaOptions.Value.PlansChangesTopic;
        var published = 0;

        foreach (var entry in entries)
        {
            if (await TryPublishWithRetryAsync(topic, entry, ct))
            {
                entry.MarkDone(DateTimeOffset.UtcNow);
                published++;
            }
            else
            {
                logger.LogWarning(
                    "Failed to publish outbox entry {EntryId} ({EventType}) after {MaxRetries} attempts",
                    entry.Id, entry.EventType, MaxRetries);
            }
        }

        await outboxRepository.SaveChangesAsync(ct);
        return published;
    }

    private async Task<bool> TryPublishWithRetryAsync(string topic, OutboxEntry entry, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxRetries; attempt++)
        {
            try
            {
                var envelope = $$"""{"eventType":"{{entry.EventType}}","payload":{{entry.Payload}}}""";
                await producer.PublishAsync(topic, entry.PartitionKey, envelope, entry.TraceParent, ct);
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
