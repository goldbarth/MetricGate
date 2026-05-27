namespace Enforcement.Domain.Events;

public sealed record UsageEvent(
    Guid TenantId,
    Guid PlanId,
    string ApiKeyHash,
    bool Allowed,
    string? DenyReason,
    DateTimeOffset OccurredAt
);
