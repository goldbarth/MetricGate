namespace Enforcement.Application.Messaging;

public sealed class KafkaOptions
{
    public string BootstrapServers { get; init; } = "localhost:9092";
    public string UsageEventsTopic { get; init; } = "usage.events";
    public int MaxBufferSize { get; init; } = 10_000;
}
