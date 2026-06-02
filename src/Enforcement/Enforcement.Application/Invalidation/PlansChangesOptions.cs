namespace Enforcement.Application.Invalidation;

/// <summary>
/// Configuration for the <c>plans.changes</c> Kafka consumer that bridges Plans events
/// onto the Redis invalidation channel (#64). Uses a dedicated consumer group so it
/// tracks its own offsets independently of Usage's consumer on the same topic.
/// </summary>
public sealed class PlansChangesOptions
{
    public string BootstrapServers { get; init; } = "localhost:9092";
    public string Topic { get; init; } = "plans.changes";
    public string ConsumerGroup { get; init; } = "enforcement-plans-changes";
}
