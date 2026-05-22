namespace Enforcement.Contracts.Check;

public sealed record PlanSummary(
    string Name,
    long MonthlyQuota,
    int RateLimitCapacity,
    double RefillRatePerSecond
);
