namespace Usage.Application.Hierarchy;

/// <summary>
/// Configuration for the <c>plans.changes</c> consumer that maintains the tenant
/// hierarchy read model.
/// </summary>
public sealed class PlansChangesOptions
{
    public string BootstrapServers { get; init; } = "localhost:9092";
    public string Topic { get; init; } = "plans.changes";
    public string ConsumerGroup { get; init; } = "usage-plans-changes";
}
