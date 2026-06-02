using System.Text.Json;
using System.Threading.Channels;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Usage.Application.Events;
using Usage.Contracts.Events;

namespace Usage.Infrastructure.Messaging;

/// <summary>
/// Processes the messages of a single Kafka partition sequentially, preserving
/// per-partition order. The owning <see cref="UsageEventConsumer"/> feeds
/// messages via <see cref="TryEnqueue"/> and reads <see cref="Pending"/> /
/// <see cref="LastCompletedOffset"/> to drive backpressure and offset commits.
/// This type never touches the <see cref="IConsumer{TKey,TValue}"/>; all Kafka
/// calls stay on the consume thread.
/// </summary>
internal sealed class PartitionWorker
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly Channel<ConsumeResult<string, string>> _channel;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _cts;
    private readonly Task _task;

    private long _pending;
    private long _lastCompletedOffset = -1;

    public PartitionWorker(
        TopicPartition partition,
        int capacity,
        IServiceScopeFactory scopeFactory,
        ILogger logger,
        CancellationToken consumerToken)
    {
        Partition = partition;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(consumerToken);
        _channel = Channel.CreateBounded<ConsumeResult<string, string>>(
            new BoundedChannelOptions(capacity)
            {
                SingleReader = true,
                SingleWriter = true,
                FullMode = BoundedChannelFullMode.Wait,
            });
        _task = Task.Run(RunAsync);
    }

    public TopicPartition Partition { get; }

    /// <summary>Messages enqueued but not yet handled — the backpressure signal.</summary>
    public long Pending => Interlocked.Read(ref _pending);

    /// <summary>Highest offset whose handler has completed, or -1 if none yet.</summary>
    public long LastCompletedOffset => Interlocked.Read(ref _lastCompletedOffset);

    public bool TryEnqueue(ConsumeResult<string, string> result)
    {
        if (!_channel.Writer.TryWrite(result))
            return false;

        Interlocked.Increment(ref _pending);
        return true;
    }

    public async Task StopAsync()
    {
        _channel.Writer.TryComplete();
        await _cts.CancelAsync();

        try
        {
            await _task;
        }
        catch (OperationCanceledException)
        {
            // expected on cancellation
        }

        _cts.Dispose();
    }

    private async Task RunAsync()
    {
        try
        {
            await foreach (var result in _channel.Reader.ReadAllAsync(_cts.Token))
            {
                // Continue the producer's trace: the consumer span is parented on the
                // traceparent carried in the message headers (#53).
                using (MessagingDiagnostics.StartConsumeActivity(Partition.Topic, result))
                {
                    var message = Deserialize(result);
                    if (message is not null)
                    {
                        using var scope = _scopeFactory.CreateScope();
                        var handler = scope.ServiceProvider.GetRequiredService<IUsageEventHandler>();
                        await handler.HandleAsync(message, _cts.Token);
                    }
                }

                // Advance even for an unparseable message so a poison record does
                // not stall the partition forever; the parse failure was logged.
                Interlocked.Exchange(ref _lastCompletedOffset, result.Offset.Value);
                Interlocked.Decrement(ref _pending);
            }
        }
        catch (OperationCanceledException)
        {
            // Worker stopped (shutdown or partition revoked). Offsets past
            // LastCompletedOffset stay uncommitted and will be redelivered.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Partition worker for {Partition} faulted; offsets after {Offset} will be redelivered.",
                Partition, LastCompletedOffset);
        }
    }

    private UsageEventMessage? Deserialize(ConsumeResult<string, string> result)
    {
        try
        {
            return JsonSerializer.Deserialize<UsageEventMessage>(result.Message.Value, SerializerOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex,
                "Skipping unparseable usage event at {Partition} offset {Offset}.",
                Partition, result.Offset.Value);
            return null;
        }
    }
}
