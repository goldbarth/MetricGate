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

    public OutboxEntry(Guid id, string eventType, string payload, DateTimeOffset createdAt, string? partitionKey = null)
    {
        Id = id;
        EventType = eventType;
        Payload = payload;
        Status = OutboxStatus.Pending;
        CreatedAt = createdAt;
        PartitionKey = partitionKey;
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
