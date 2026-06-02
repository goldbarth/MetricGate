using System.Text.Json;
using Enforcement.Application.Events;
using Enforcement.Application.Messaging;
using Enforcement.Domain.Events;
using Enforcement.Domain.Outbox;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Enforcement.Infrastructure.Events;

internal sealed class OutboxUsageEventPublisher(
    IKafkaProducer producer,
    IOutboxRepository outboxRepository,
    IOptions<KafkaOptions> kafkaOptions,
    ILogger<OutboxUsageEventPublisher> logger) : IUsageEventPublisher
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async Task PublishAsync(UsageEvent usageEvent, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(usageEvent, SerializerOptions);
        var partitionKey = usageEvent.TenantId.ToString();
        var topic = kafkaOptions.Value.UsageEventsTopic;

        try
        {
            // Inline publish on the request thread: the producer picks up the ambient
            // activity as parent, so no stored traceparent is needed here.
            await producer.PublishAsync(topic, partitionKey, payload, traceParent: null, ct);
            return;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex,
                "Kafka publish failed for tenant {TenantId}, buffering to outbox",
                usageEvent.TenantId);
        }

        var pendingCount = await outboxRepository.CountPendingAsync(ct);
        if (pendingCount >= kafkaOptions.Value.MaxBufferSize)
        {
            logger.LogWarning(
                "Outbox buffer full ({MaxBufferSize} pending entries), dropping usage event for tenant {TenantId}",
                kafkaOptions.Value.MaxBufferSize, usageEvent.TenantId);
            return;
        }

        var entry = new OutboxEntry(
            id: Guid.NewGuid(),
            eventType: "UsageEvent",
            payload: payload,
            createdAt: DateTimeOffset.UtcNow,
            partitionKey: partitionKey);

        await outboxRepository.AddAsync(entry, ct);
        await outboxRepository.SaveChangesAsync(ct);
    }
}
