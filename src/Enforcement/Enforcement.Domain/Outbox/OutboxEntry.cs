using System.Diagnostics;

namespace Enforcement.Domain.Outbox;

public sealed class OutboxEntry
{
    public Guid Id { get; }
    public string EventType { get; }
    public string Payload { get; }
    public OutboxStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? LockedAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public string? PartitionKey { get; }

    /// <summary>
    /// W3C <c>traceparent</c> of the trace that produced this entry, captured at
    /// construction time. The background publisher replays it as a Kafka header so the
    /// asynchronous publish stays on the originating request's trace even though it runs
    /// later, on a different thread (see #53). Null when no trace was active.
    /// </summary>
    public string? TraceParent { get; }

    public OutboxEntry(
        Guid id,
        string eventType,
        string payload,
        DateTimeOffset createdAt,
        string? partitionKey = null,
        string? traceParent = null)
    {
        Id = id;
        EventType = eventType;
        Payload = payload;
        Status = OutboxStatus.Pending;
        CreatedAt = createdAt;
        PartitionKey = partitionKey;
        TraceParent = traceParent ?? Activity.Current?.Id;
    }

    public void Lock(DateTimeOffset lockedAt)
    {
        Status = OutboxStatus.Processing;
        LockedAt = lockedAt;
    }

    public void MarkDone(DateTimeOffset processedAt)
    {
        Status = OutboxStatus.Done;
        ProcessedAt = processedAt;
    }
}
