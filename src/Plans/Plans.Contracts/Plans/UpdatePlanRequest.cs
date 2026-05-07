namespace Plans.Contracts.Plans;

public sealed record UpdatePlanRequest(
    int MonthlyQuota,
    int RateLimitCapacity,
    decimal RefillRatePerSecond);
