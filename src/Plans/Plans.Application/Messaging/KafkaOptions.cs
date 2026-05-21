namespace Plans.Application.Messaging;

public sealed class KafkaOptions
{
    public string BootstrapServers { get; init; } = "localhost:9092";
    public string PlansChangesTopic { get; init; } = "plans.changes";
}
