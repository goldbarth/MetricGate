using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using Shouldly;
using Usage.Infrastructure.Messaging;

namespace Tests.Usage.Unit.Messaging;

/// <summary>
/// Verifies the consumer side of the cross-service Kafka trace propagation (#53):
/// the W3C <c>traceparent</c> a producer writes into a message header is the producer
/// span's <c>Activity.Id</c>, and the consumer must continue that exact trace. An
/// <see cref="ActivityListener"/> is required because activities are only created when a
/// listener samples the source.
/// </summary>
public sealed class MessagingDiagnosticsTests : IDisposable
{
    private const string Topic = "usage.events";

    private readonly ActivityListener _listener;

    public MessagingDiagnosticsTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == MessagingDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose() => _listener.Dispose();

    // ── Producer → consumer round-trip ──

    [Fact]
    public void StartConsumeActivity_ContinuesTrace_FromProducerInjectedHeader()
    {
        // Arrange — a producer span produces the exact traceparent the KafkaProducer injects
        // (activity.Id). End it before consuming so the consumer cannot accidentally parent on
        // the ambient activity — the link must come purely from the header.
        ActivityTraceId expectedTraceId;
        ActivitySpanId expectedParentSpan;
        string traceParent;
        using (var producerSource = new ActivitySource(MessagingDiagnostics.ActivitySourceName))
        using (var producer = producerSource.StartActivity($"{Topic} publish", ActivityKind.Producer))
        {
            producer.ShouldNotBeNull();
            expectedTraceId = producer.TraceId;
            expectedParentSpan = producer.SpanId;
            traceParent = producer.Id!;
        }

        Activity.Current.ShouldBeNull();

        var result = ResultWith(HeadersWithTraceParent(traceParent));

        // Act
        using var consumer = MessagingDiagnostics.StartConsumeActivity(Topic, result);

        // Assert — same trace, parented on the producer span.
        consumer.ShouldNotBeNull();
        consumer.Kind.ShouldBe(ActivityKind.Consumer);
        consumer.TraceId.ShouldBe(expectedTraceId);
        consumer.ParentSpanId.ShouldBe(expectedParentSpan);
    }

    // ── No trace context ──

    [Fact]
    public void StartConsumeActivity_StartsRootSpan_WhenNoTraceParentHeader()
    {
        var result = ResultWith(new Headers());

        using var consumer = MessagingDiagnostics.StartConsumeActivity(Topic, result);

        consumer.ShouldNotBeNull();
        consumer.Kind.ShouldBe(ActivityKind.Consumer);
        // A root span has no parent.
        consumer.ParentSpanId.ShouldBe(default(ActivitySpanId));
    }

    // ── Messaging tags ──

    [Fact]
    public void StartConsumeActivity_SetsKafkaMessagingTags()
    {
        var result = ResultWith(new Headers());

        using var consumer = MessagingDiagnostics.StartConsumeActivity(Topic, result);

        consumer.ShouldNotBeNull();
        consumer.GetTagItem("messaging.system").ShouldBe("kafka");
        consumer.GetTagItem("messaging.destination.name").ShouldBe(Topic);
        consumer.GetTagItem("messaging.operation").ShouldBe("receive");
        consumer.GetTagItem("messaging.kafka.partition").ShouldBe(2);
        consumer.GetTagItem("messaging.kafka.message.offset").ShouldBe(42L);
    }

    private static Headers HeadersWithTraceParent(string traceParent)
    {
        var headers = new Headers();
        headers.Add("traceparent", Encoding.UTF8.GetBytes(traceParent));
        return headers;
    }

    private static ConsumeResult<string, string> ResultWith(Headers headers) => new()
    {
        Topic = Topic,
        Partition = new Partition(2),
        Offset = new Offset(42),
        Message = new Message<string, string> { Key = "tenant", Value = "{}", Headers = headers },
    };
}
