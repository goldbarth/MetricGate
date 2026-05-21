namespace Plans.Contracts.Events;

public sealed record PlanUpdatedEvent(
    Guid PlanId,
    Guid OwnerTenantId,
    long MonthlyQuota,
    int RateLimitCapacity,
    double RefillRatePerSecond,
    DateTimeOffset UpdatedAt)
{
    public string EventVersion { get; } = "1";
}
