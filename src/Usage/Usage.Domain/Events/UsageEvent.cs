namespace Usage.Domain.Events;

/// <summary>
/// An append-only record of a single enforcement decision, persisted from the
/// <c>usage.events</c> stream. <see cref="EventId"/> is the producer-assigned
/// idempotency key; <see cref="Timestamp"/> is the partition key (monthly range).
/// </summary>
public sealed class UsageEvent
{
    public Guid Id { get; }
    public Guid EventId { get; }
    public Guid TenantId { get; }
    public Guid ApiKeyId { get; }
    public DateTimeOffset Timestamp { get; }

    /// <summary>Caller-supplied target endpoint; Enforcement cannot know it, so it may be null.</summary>
    public string? Endpoint { get; }

    public bool Allowed { get; }

    /// <summary>Caller-supplied upstream latency in milliseconds; null when not reported.</summary>
    public int? ResponseTimeMs { get; }

    public UsageEvent(
        Guid id,
        Guid eventId,
        Guid tenantId,
        Guid apiKeyId,
        DateTimeOffset timestamp,
        bool allowed,
        string? endpoint = null,
        int? responseTimeMs = null)
    {
        Id = id;
        EventId = eventId;
        TenantId = tenantId;
        ApiKeyId = apiKeyId;
        Timestamp = timestamp;
        Allowed = allowed;
        Endpoint = endpoint;
        ResponseTimeMs = responseTimeMs;
    }
}
