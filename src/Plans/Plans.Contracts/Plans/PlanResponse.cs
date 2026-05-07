namespace Plans.Contracts.Plans;

public sealed record PlanResponse(
    Guid Id,
    Guid OwnerTenantId,
    string Name,
    int MonthlyQuota,
    int RateLimitCapacity,
    decimal RefillRatePerSecond);
