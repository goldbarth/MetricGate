namespace Plans.Contracts.Plans;

public sealed record CreatePlanRequest(
    Guid OwnerTenantId,
    string Name,
    int MonthlyQuota,
    int RateLimitCapacity,
    decimal RefillRatePerSecond);
