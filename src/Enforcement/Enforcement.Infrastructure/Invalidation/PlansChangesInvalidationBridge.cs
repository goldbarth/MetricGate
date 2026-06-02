using System.Text.Json;
using Confluent.Kafka;
using Enforcement.Application.Invalidation;
using Enforcement.Infrastructure.Messaging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Enforcement.Infrastructure.Invalidation;

/// <summary>
/// Bridges the Plans <c>plans.changes</c> Kafka topic onto the Redis
/// <c>metricgate:invalidations</c> pub/sub channel (#64). Plans owns only the Kafka outbox
/// (no Redis dependency); this consumer maps each cache-relevant event to an
/// <see cref="InvalidationMessage"/> and republishes it, after which the existing
/// <see cref="InvalidationSubscriber"/> (#31) fans it out to every Enforcement instance for
/// sub-ms eviction.
///
/// Sequential, with a manual commit only after a successful Redis publish, so a publish
/// failure re-reads the same offset instead of silently dropping an invalidation. Redelivery
/// is safe: eviction is idempotent (deleting an already-absent key is a no-op) and per-tenant
/// ordering is preserved by the Kafka partition key (tenantId).
/// </summary>
public sealed class PlansChangesInvalidationBridge(
    IConnectionMultiplexer redis,
    IOptions<PlansChangesOptions> options,
    ILogger<PlansChangesInvalidationBridge> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private static readonly TimeSpan PollTimeout = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    private readonly PlansChangesOptions _options = options.Value;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
        => Task.Run(() => ConsumeLoop(stoppingToken), stoppingToken);

    private async Task ConsumeLoop(CancellationToken stoppingToken)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = _options.BootstrapServers,
            GroupId = _options.ConsumerGroup,
            EnableAutoCommit = false,
            EnableAutoOffsetStore = false,
            AutoOffsetReset = AutoOffsetReset.Earliest,
        };

        using var consumer = new ConsumerBuilder<string, string>(config)
            .SetErrorHandler((_, e) => logger.LogError("plans.changes consumer error: {Reason}", e.Reason))
            .Build();

        consumer.Subscribe(_options.Topic);
        logger.LogInformation(
            "Bridging {Topic} to Redis {Channel} as group {Group}.",
            _options.Topic, InvalidationSubscriber.Channel, _options.ConsumerGroup);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? result;
                try
                {
                    result = consumer.Consume(PollTimeout);
                }
                catch (ConsumeException ex)
                {
                    logger.LogError(ex, "Consume failed: {Reason}", ex.Error.Reason);
                    continue;
                }

                if (result is null)
                    continue;

                await ProcessAsync(consumer, result, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // graceful shutdown
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task ProcessAsync(
        IConsumer<string, string> consumer,
        ConsumeResult<string, string> result,
        CancellationToken ct)
    {
        // Continue the producer's trace: the consumer span is parented on the traceparent
        // carried in the message headers (#53), so the Redis publish nests under it.
        using var activity = MessagingDiagnostics.StartConsumeActivity(_options.Topic, result);

        PlansChangeEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<PlansChangeEnvelope>(result.Message.Value, Json);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Skipping unparseable plans.changes message at offset {Offset}.", result.Offset.Value);
            consumer.Commit(result);
            return;
        }

        if (envelope is null)
        {
            consumer.Commit(result);
            return;
        }

        var message = PlansChangeInvalidationMapper.Map(envelope);
        if (message is null)
        {
            // Not a cache-relevant event (e.g. TenantCreated/Deleted): nothing to publish.
            logger.LogDebug("Ignoring plans.changes event {EventType}.", envelope.EventType);
            consumer.Commit(result);
            return;
        }

        // Carry the originating Plans trace across the Redis hop so the Enforcement eviction span
        // links back to it (#63). The consume span (activity) is already parented on the Kafka
        // header's traceparent, so its context is the Plans trace; stamp it explicitly rather than
        // relying on Activity.Current surviving the async publish.
        message = message with { TraceParent = activity?.Id, TraceState = activity?.TraceStateString };

        try
        {
            await PublishAsync(message, ct);
            consumer.Commit(result);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Redis publish failed (e.g. Redis down). Don't commit; re-read the same offset so
            // the invalidation is never silently dropped — eviction must not be lost.
            logger.LogError(ex, "Failed to publish invalidation for {EventType}; retrying.", envelope.EventType);
            consumer.Seek(result.TopicPartitionOffset);
            await Task.Delay(RetryDelay, ct);
        }
    }

    private async Task PublishAsync(InvalidationMessage message, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var subscriber = redis.GetSubscriber();
        await subscriber.PublishAsync(
            RedisChannel.Literal(InvalidationSubscriber.Channel),
            JsonSerializer.Serialize(message));
    }
}
