namespace Plans.Application.Messaging;

public interface IKafkaProducer
{
    Task PublishAsync(string topic, string? partitionKey, string payload, CancellationToken ct = default);
}
