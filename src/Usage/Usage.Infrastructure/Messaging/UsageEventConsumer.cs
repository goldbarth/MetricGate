using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Usage.Application.Messaging;

namespace Usage.Infrastructure.Messaging;

/// <summary>
/// Background consumer for the <c>usage.events</c> topic. Runs a single consume
/// loop and fans messages out to one <see cref="PartitionWorker"/> per assigned
/// partition (parallel across partitions, ordered within each). Offsets are
/// committed manually, only after a message's handler has completed. All Kafka
/// API calls (Consume, Pause, Resume, Commit, assign/revoke) happen on the
/// consume thread; workers only run the handler.
/// </summary>
public sealed class UsageEventConsumer(
    IOptions<KafkaConsumerOptions> options,
    IServiceScopeFactory scopeFactory,
    ConsumerHeartbeat heartbeat,
    ILogger<UsageEventConsumer> logger) : BackgroundService
{
    private static readonly TimeSpan ConsumePollTimeout = TimeSpan.FromMilliseconds(200);

    private readonly KafkaConsumerOptions _options = options.Value;

    private readonly Dictionary<TopicPartition, PartitionWorker> _workers = new();
    private readonly HashSet<TopicPartition> _paused = new();
    private readonly Dictionary<TopicPartition, long> _committed = new();

    private CancellationToken _stoppingToken;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
        => Task.Run(() => ConsumeLoop(stoppingToken), stoppingToken);

    private void ConsumeLoop(CancellationToken stoppingToken)
    {
        _stoppingToken = stoppingToken;

        var config = new ConsumerConfig
        {
            BootstrapServers = _options.BootstrapServers,
            GroupId = _options.ConsumerGroup,
            EnableAutoCommit = false,
            EnableAutoOffsetStore = false,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            PartitionAssignmentStrategy = PartitionAssignmentStrategy.CooperativeSticky,
        };

        using var consumer = new ConsumerBuilder<string, string>(config)
            .SetPartitionsAssignedHandler((_, partitions) => OnPartitionsAssigned(partitions))
            .SetPartitionsRevokedHandler((c, partitions) => OnPartitionsRevoked(c, partitions))
            .SetErrorHandler((_, e) => logger.LogError("Kafka consumer error: {Reason}", e.Reason))
            .Build();

        consumer.Subscribe(_options.UsageEventsTopic);
        logger.LogInformation(
            "Consuming {Topic} as group {Group}.", _options.UsageEventsTopic, _options.ConsumerGroup);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                // Mark the consume thread alive each iteration (~every poll timeout), so the
                // Kafka consumer health check can detect a stuck/dead consumer as Degraded.
                heartbeat.Beat();

                ResumeDrainedPartitions(consumer);
                CommitCompletedOffsets(consumer);

                ConsumeResult<string, string>? result;
                try
                {
                    result = consumer.Consume(ConsumePollTimeout);
                }
                catch (ConsumeException ex)
                {
                    logger.LogError(ex, "Consume failed: {Reason}", ex.Error.Reason);
                    continue;
                }

                if (result is null)
                    continue;

                Route(consumer, result);
            }
        }
        catch (OperationCanceledException)
        {
            // graceful shutdown
        }
        finally
        {
            CommitCompletedOffsets(consumer);
            StopAllWorkers();
            consumer.Close();
        }
    }

    private void Route(IConsumer<string, string> consumer, ConsumeResult<string, string> result)
    {
        if (!_workers.TryGetValue(result.TopicPartition, out var worker))
            worker = CreateWorker(result.TopicPartition);

        if (!worker.TryEnqueue(result))
        {
            logger.LogWarning(
                "Buffer unexpectedly full for {Partition}; pausing.", result.TopicPartition);
        }

        // Backpressure: once a partition has buffered its full quota, stop pulling
        // from it until the worker drains (see ResumeDrainedPartitions).
        if (worker.Pending >= _options.MaxInFlightPerPartition && _paused.Add(result.TopicPartition))
            consumer.Pause([result.TopicPartition]);
    }

    private void ResumeDrainedPartitions(IConsumer<string, string> consumer)
    {
        if (_paused.Count == 0)
            return;

        var resumeThreshold = _options.MaxInFlightPerPartition / 2;
        foreach (var partition in _paused.ToArray())
        {
            if (_workers.TryGetValue(partition, out var worker) && worker.Pending <= resumeThreshold)
            {
                consumer.Resume([partition]);
                _paused.Remove(partition);
            }
        }
    }

    private void CommitCompletedOffsets(IConsumer<string, string> consumer)
    {
        foreach (var (partition, worker) in _workers)
        {
            var completed = worker.LastCompletedOffset;
            if (completed < 0)
                continue;

            if (_committed.TryGetValue(partition, out var alreadyCommitted) && completed <= alreadyCommitted)
                continue;

            // Commit the next offset to read (completed + 1), the Kafka convention.
            consumer.Commit([new TopicPartitionOffset(partition, new Offset(completed + 1))]);
            _committed[partition] = completed;
        }
    }

    private void OnPartitionsAssigned(IReadOnlyList<TopicPartition> partitions)
    {
        foreach (var partition in partitions)
        {
            if (!_workers.ContainsKey(partition))
                CreateWorker(partition);
        }

        if (partitions.Count > 0)
            logger.LogInformation("Assigned partitions: {Partitions}", string.Join(", ", partitions));
    }

    private void OnPartitionsRevoked(IConsumer<string, string> consumer, IReadOnlyList<TopicPartitionOffset> partitions)
    {
        // Commit whatever finished before releasing the partitions, then stop their
        // workers. Anything still in flight stays uncommitted and is redelivered to
        // the new owner — at-least-once delivery across the rebalance.
        CommitCompletedOffsets(consumer);

        foreach (var tpo in partitions)
        {
            var partition = tpo.TopicPartition;
            if (_workers.Remove(partition, out var worker))
                worker.StopAsync().GetAwaiter().GetResult();

            _paused.Remove(partition);
            _committed.Remove(partition);
        }

        if (partitions.Count > 0)
            logger.LogInformation(
                "Revoked partitions: {Partitions}",
                string.Join(", ", partitions.Select(p => p.TopicPartition)));
    }

    private PartitionWorker CreateWorker(TopicPartition partition)
    {
        var worker = new PartitionWorker(
            partition, _options.MaxInFlightPerPartition, scopeFactory, logger, _stoppingToken);
        _workers[partition] = worker;
        return worker;
    }

    private void StopAllWorkers()
    {
        foreach (var worker in _workers.Values)
            worker.StopAsync().GetAwaiter().GetResult();

        _workers.Clear();
        _paused.Clear();
        _committed.Clear();
    }
}
