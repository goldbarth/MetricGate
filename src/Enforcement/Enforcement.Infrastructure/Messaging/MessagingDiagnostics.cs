using System.Diagnostics;
using System.Text;
using Confluent.Kafka;

namespace Enforcement.Infrastructure.Messaging;

/// <summary>
/// Holds the <see cref="ActivitySource"/> for Enforcement's Kafka producer and the
/// <c>plans.changes</c> consumer. Producer spans carry the W3C trace context into
/// <c>usage.events</c> headers; consumer spans are started as children of the producer's
/// trace via the extracted <c>traceparent</c>, so a Plans request that crosses into
/// Enforcement over Kafka stays on the originating trace (#53). Registered with the tracer
/// provider in Enforcement.Api Observability.
/// </summary>
public static class MessagingDiagnostics
{
    public const string ActivitySourceName = "MetricGate.Enforcement.Messaging";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    /// <summary>
    /// Starts a consumer span for a received message, parented on the producer's trace when a
    /// <c>traceparent</c> header is present, otherwise a new root span. Returns null when no
    /// listener samples the activity; callers must null-check.
    /// </summary>
    public static Activity? StartConsumeActivity(string topic, ConsumeResult<string, string> result)
    {
        var traceParent = ExtractTraceParent(result.Message.Headers);

        var activity = string.IsNullOrEmpty(traceParent)
            ? ActivitySource.StartActivity($"{topic} receive", ActivityKind.Consumer)
            : ActivitySource.StartActivity($"{topic} receive", ActivityKind.Consumer, traceParent);

        if (activity is not null)
        {
            activity.SetTag("messaging.system", "kafka");
            activity.SetTag("messaging.destination.name", topic);
            activity.SetTag("messaging.operation", "receive");
            activity.SetTag("messaging.kafka.partition", result.Partition.Value);
            activity.SetTag("messaging.kafka.message.offset", result.Offset.Value);
        }

        return activity;
    }

    private static string? ExtractTraceParent(Headers? headers)
    {
        if (headers is not null && headers.TryGetLastBytes("traceparent", out var bytes))
            return Encoding.UTF8.GetString(bytes);

        return null;
    }

    /// <summary>
    /// Starts a span for handling a Redis invalidation, parented on the originating Plans trace
    /// when the message carries a <c>traceparent</c> (#63), otherwise a new root span. Restores
    /// both W3C fields so the eviction links back to the Plans operation in Jaeger. Returns null
    /// when no listener samples the activity; callers must null-check.
    /// </summary>
    public static Activity? StartInvalidationActivity(string eventType, string? traceParent, string? traceState)
    {
        const string channel = "metricgate:invalidations";

        var activity = string.IsNullOrEmpty(traceParent)
            ? ActivitySource.StartActivity($"{channel} process", ActivityKind.Consumer)
            : ActivitySource.StartActivity(
                $"{channel} process",
                ActivityKind.Consumer,
                ActivityContext.Parse(traceParent, traceState));

        if (activity is not null)
        {
            activity.SetTag("messaging.system", "redis");
            activity.SetTag("messaging.destination.name", channel);
            activity.SetTag("messaging.operation", "process");
            activity.SetTag("invalidation.event_type", eventType);
        }

        return activity;
    }
}
