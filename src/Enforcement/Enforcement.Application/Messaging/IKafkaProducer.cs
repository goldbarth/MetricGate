namespace Enforcement.Application.Messaging;

public interface IKafkaProducer
{
    Task PublishAsync(
        string topic,
        string? partitionKey,
        string payload,
        string? traceParent = null,
        CancellationToken ct = default);
}
