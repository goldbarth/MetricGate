using System.Diagnostics;
using System.Text;
using Confluent.Kafka;

namespace Usage.Infrastructure.Messaging;

/// <summary>
/// Holds the <see cref="ActivitySource"/> for Usage's Kafka consumers and extracts the W3C
/// trace context that producers inject into message headers (#53). Consumer spans are started
/// as children of the producer span via the extracted <c>traceparent</c>, so a request that
/// crosses into Usage over Kafka stays on the originating trace. Registered with the tracer
/// provider in Usage.Api Observability.
/// </summary>
public static class MessagingDiagnostics
{
    public const string ActivitySourceName = "MetricGate.Usage.Messaging";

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
}
