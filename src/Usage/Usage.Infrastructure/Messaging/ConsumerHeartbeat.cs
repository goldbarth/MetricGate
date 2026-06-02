namespace Usage.Infrastructure.Messaging;

/// <summary>
/// Records the last time the <see cref="UsageEventConsumer"/> ran a poll-loop iteration.
/// The loop ticks roughly every poll timeout (~200ms) whether or not messages arrive, so a
/// recent beat means the consume thread is alive and polling; a stale beat means the thread
/// is stuck or dead. Shared as a singleton between the consumer (writer) and the Kafka
/// consumer health check (reader). Thread-safe via interlocked access to the tick count.
/// </summary>
public sealed class ConsumerHeartbeat
{
    private long _lastBeatTicks;

    public ConsumerHeartbeat() : this(DateTimeOffset.UtcNow)
    {
    }

    /// <summary>Seeds the initial beat — used by tests to simulate a stale consumer.</summary>
    internal ConsumerHeartbeat(DateTimeOffset initialBeat) => _lastBeatTicks = initialBeat.UtcTicks;

    public void Beat() => Interlocked.Exchange(ref _lastBeatTicks, DateTimeOffset.UtcNow.UtcTicks);

    public DateTimeOffset LastBeat => new(Interlocked.Read(ref _lastBeatTicks), TimeSpan.Zero);
}
