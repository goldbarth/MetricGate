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

    public async Task PublishAsync(string topic, string? partitionKey, string payload, CancellationToken ct = default)
    {
        var message = new Message<string?, string> { Key = partitionKey, Value = payload };
        var result = await _producer.ProduceAsync(topic, message, ct);

        _logger.LogDebug(
            "Published to {Topic} partition {Partition} offset {Offset}",
            result.Topic, result.Partition.Value, result.Offset.Value);
    }

    public void Dispose() => _producer.Dispose();
}
