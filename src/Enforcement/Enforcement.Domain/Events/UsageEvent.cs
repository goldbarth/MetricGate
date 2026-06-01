namespace Enforcement.Domain.Events;

public sealed record UsageEvent(
    Guid EventId,
    Guid TenantId,
    Guid PlanId,
    Guid ApiKeyId,
    bool Allowed,
    string? DenyReason,
    DateTimeOffset OccurredAt
);
