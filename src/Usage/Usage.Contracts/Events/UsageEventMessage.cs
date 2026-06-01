namespace Usage.Contracts.Events;

/// <summary>
/// Wire contract for a message on the <c>usage.events</c> Kafka topic. Mirrors the
/// shape the Enforcement service publishes; field names map to the producer's
/// camelCase JSON (<see cref="System.Text.Json.JsonSerializerDefaults.Web"/>).
/// </summary>
/// <remarks>
/// <see cref="EventId"/> is the producer-assigned idempotency key used by the
/// persistence handler (#46). <see cref="PlanId"/> and <see cref="DenyReason"/>
/// have no column in the #45 entity and are not persisted.
/// </remarks>
public sealed record UsageEventMessage(
    Guid EventId,
    Guid TenantId,
    Guid PlanId,
    Guid ApiKeyId,
    bool Allowed,
    string? DenyReason,
    DateTimeOffset OccurredAt
);
