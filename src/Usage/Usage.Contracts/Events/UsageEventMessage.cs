namespace Usage.Contracts.Events;

/// <summary>
/// Wire contract for a message on the <c>usage.events</c> Kafka topic.
/// Mirrors the shape the Enforcement service currently publishes; field names
/// map to the producer's camelCase JSON (<see cref="System.Text.Json.JsonSerializerDefaults.Web"/>).
/// </summary>
/// <remarks>
/// <see cref="ApiKeyHash"/> is a placeholder for the domain <c>ApiKeyId</c> the
/// Usage entity (#45) needs. The producer does not emit <c>ApiKeyId</c> yet and
/// a hash must not travel on the bus long-term — both are corrected in #62.
/// When #62 lands this field becomes <c>ApiKeyId</c> (a single-line swap).
/// </remarks>
public sealed record UsageEventMessage(
    Guid TenantId,
    Guid PlanId,
    string ApiKeyHash,
    bool Allowed,
    string? DenyReason,
    DateTimeOffset OccurredAt
);
