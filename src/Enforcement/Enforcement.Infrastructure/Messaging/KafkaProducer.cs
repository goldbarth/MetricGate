using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using Enforcement.Application.Messaging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Enforcement.Infrastructure.Messaging;

internal sealed class KafkaProducer : IKafkaProducer, IDisposable
{
    private readonly IProducer<string?, string> _producer;
    private readonly ILogger<KafkaProducer> _logger;

    public KafkaProducer(IOptions<KafkaOptions> options, ILogger<KafkaProducer> logger)
    {
        _logger = logger;
        var config = new ProducerConfig { BootstrapServers = options.Value.BootstrapServers };
        _producer = new ProducerBuilder<string?, string>(config).Build();
    }

    public async Task PublishAsync(
        string topic,
        string? partitionKey,
        string payload,
        string? traceParent = null,
        CancellationToken ct = default)
    {
        // Parent the producer span on the originating trace: the stored traceparent for a
        // buffered (outbox) publish, or the ambient activity for an inline publish. The
        // resulting span id is injected into the message headers so the consumer continues
        // the same trace (#53).
        using var activity = string.IsNullOrEmpty(traceParent)
            ? MessagingDiagnostics.ActivitySource.StartActivity($"{topic} publish", ActivityKind.Producer)
            : MessagingDiagnostics.ActivitySource.StartActivity($"{topic} publish", ActivityKind.Producer, traceParent);

        if (activity is not null)
        {
            activity.SetTag("messaging.system", "kafka");
            activity.SetTag("messaging.destination.name", topic);
            activity.SetTag("messaging.operation", "publish");
            if (partitionKey is not null)
                activity.SetTag("messaging.kafka.message.key", partitionKey);
        }

        var headers = new Headers();
        InjectTraceContext(headers, activity, traceParent);

        var message = new Message<string?, string> { Key = partitionKey, Value = payload, Headers = headers };
        var result = await _producer.ProduceAsync(topic, message, ct);

        _logger.LogDebug(
            "Published to {Topic} partition {Partition} offset {Offset}",
            result.Topic, result.Partition.Value, result.Offset.Value);
    }

    private static void InjectTraceContext(Headers headers, Activity? activity, string? fallbackTraceParent)
    {
        // Prefer the live producer span; fall back to the stored traceparent if no span was
        // sampled, so the trace id still reaches the consumer.
        var traceParent = activity?.Id ?? fallbackTraceParent;
        if (string.IsNullOrEmpty(traceParent))
            return;

        headers.Add("traceparent", Encoding.UTF8.GetBytes(traceParent));

        var traceState = activity?.TraceStateString;
        if (!string.IsNullOrEmpty(traceState))
            headers.Add("tracestate", Encoding.UTF8.GetBytes(traceState));
    }

    public void Dispose() => _producer.Dispose();
}
