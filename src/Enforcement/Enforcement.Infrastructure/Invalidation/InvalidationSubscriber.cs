using System.Text.Json;
using Enforcement.Application.Invalidation;
using Enforcement.Infrastructure.Messaging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Enforcement.Infrastructure.Invalidation;

public sealed class InvalidationSubscriber(
    IConnectionMultiplexer redis,
    IEnumerable<IInvalidationHandler> handlers,
    ILogger<InvalidationSubscriber> logger) : BackgroundService
{
    public const string Channel = "metricgate:invalidations";

    private readonly IReadOnlyDictionary<string, IInvalidationHandler> _handlers =
        handlers.ToDictionary(h => h.EventType);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var subscriber = redis.GetSubscriber();
        await subscriber.SubscribeAsync(RedisChannel.Literal(Channel), OnMessage);

        logger.LogInformation("Subscribed to Redis channel {Channel}.", Channel);

        await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        await subscriber.UnsubscribeAsync(RedisChannel.Literal(Channel));
    }

    private void OnMessage(RedisChannel channel, RedisValue value)
    {
        if (!value.HasValue)
            return;

        _ = HandleAsync((string)value!);
    }

    private async Task HandleAsync(string raw)
    {
        InvalidationMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<InvalidationMessage>(raw);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Failed to deserialize invalidation message: {Raw}", raw);
            return;
        }

        if (message is null)
            return;

        // Restore the originating Plans trace (#63) so the handler's eviction nests under a span
        // parented on that trace, linking the two ends in Jaeger.
        using var activity = MessagingDiagnostics.StartInvalidationActivity(
            message.EventType, message.TraceParent, message.TraceState);

        if (!_handlers.TryGetValue(message.EventType, out var handler))
        {
            logger.LogDebug("No handler registered for event type {EventType}.", message.EventType);
            return;
        }

        try
        {
            await handler.HandleAsync(message.Payload);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Handler for {EventType} failed. Invalidation skipped — TTL backstop will expire entry.",
                message.EventType);
        }
    }
}
