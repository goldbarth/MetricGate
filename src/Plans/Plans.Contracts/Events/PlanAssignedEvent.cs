namespace Plans.Contracts.Events;

public sealed record PlanAssignedEvent(
    Guid AssignmentId,
    Guid TenantId,
    Guid PlanId,
    long MonthlyQuota,
    int RateLimitCapacity,
    double RefillRatePerSecond,
    DateTimeOffset ValidFrom)
{
    public string EventVersion { get; } = "1";
}
