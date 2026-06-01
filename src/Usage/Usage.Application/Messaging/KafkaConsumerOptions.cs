namespace Usage.Application.Messaging;

/// <summary>
/// Configuration for the <c>usage.events</c> Kafka consumer.
/// </summary>
public sealed class KafkaConsumerOptions
{
    public string BootstrapServers { get; init; } = "localhost:9092";
    public string UsageEventsTopic { get; init; } = "usage.events";
    public string ConsumerGroup { get; init; } = "usage-service";

    /// <summary>
    /// Maximum number of buffered/in-flight messages per assigned partition.
    /// Acts as the backpressure bound: when a partition's buffer is full the
    /// consume loop pauses that partition until its worker drains it.
    /// </summary>
    public int MaxInFlightPerPartition { get; init; } = 100;
}
