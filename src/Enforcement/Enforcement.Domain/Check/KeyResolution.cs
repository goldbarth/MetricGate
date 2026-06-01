namespace Enforcement.Domain.Check;

public sealed record KeyResolution(
    Guid ApiKeyId,
    Guid TenantId,
    Guid PlanId,
    string PlanName,
    long MonthlyQuota,
    int RateLimitCapacity,
    double RefillRatePerSecond,
    bool IsRevoked
);
