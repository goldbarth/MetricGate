using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Usage.Application.Hierarchy;
using Usage.Contracts.PlansChanges;
using Usage.Infrastructure.Messaging;

namespace Usage.Infrastructure.Hierarchy;

/// <summary>
/// Consumes the <c>plans.changes</c> topic and applies tenant events to the local
/// hierarchy read model. Sequential with manual commits after a successful apply,
/// so the read model stays consistent and a redelivery is idempotent. When Plans is
/// down no messages arrive; the consumer keeps running and drains them once Plans
/// recovers and its outbox flushes.
/// </summary>
public sealed class PlansChangesConsumer(
    IServiceScopeFactory scopeFactory,
    IOptions<PlansChangesOptions> options,
    ILogger<PlansChangesConsumer> logger) : BackgroundService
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
        logger.LogInformation("Consuming {Topic} as group {Group}.", _options.Topic, _options.ConsumerGroup);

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
        // carried in the message headers (#53). Wraps deserialize + dispatch so the read-model
        // apply (and its DB spans) nest under it.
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

        try
        {
            await DispatchAsync(envelope, ct);
            consumer.Commit(result);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Transient failure (e.g. DB). Don't commit; re-read the same offset so
            // the read model is never silently left behind.
            logger.LogError(ex, "Failed to apply plans.changes event {EventType}; retrying.", envelope.EventType);
            consumer.Seek(result.TopicPartitionOffset);
            await Task.Delay(RetryDelay, ct);
        }
    }

    private async Task DispatchAsync(PlansChangeEnvelope envelope, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var projection = scope.ServiceProvider.GetRequiredService<ITenantHierarchyProjection>();

        switch (envelope.EventType)
        {
            case PlansChangeEventTypes.TenantCreated:
                await projection.ApplyCreatedAsync(Payload<TenantCreatedMessage>(envelope), ct);
                break;
            case PlansChangeEventTypes.TenantHierarchyChanged:
                await projection.ApplyHierarchyChangedAsync(Payload<TenantHierarchyChangedMessage>(envelope), ct);
                break;
            case PlansChangeEventTypes.TenantDeleted:
                await projection.ApplyDeletedAsync(Payload<TenantDeletedMessage>(envelope), ct);
                break;
            default:
                // Other plans.changes events (e.g. ApiKeyRevokedEvent) are not part of
                // the hierarchy read model; ignore and let the caller commit.
                logger.LogDebug("Ignoring plans.changes event {EventType}.", envelope.EventType);
                break;
        }
    }

    private static T Payload<T>(PlansChangeEnvelope envelope) =>
        envelope.Payload.Deserialize<T>(Json)
        ?? throw new JsonException($"Empty payload for {envelope.EventType}.");
}
