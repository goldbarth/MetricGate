namespace Plans.Contracts.Resolution;

/// <summary>
/// Internal resolution of an API key hash to its tenant, effective plan limits,
/// and revocation status. Consumed by the Enforcement service on a cache miss.
/// </summary>
public sealed record KeyResolutionResponse(
    Guid ApiKeyId,
    Guid TenantId,
    Guid PlanId,
    string PlanName,
    int MonthlyQuota,
    int RateLimitCapacity,
    decimal RefillRatePerSecond,
    bool IsRevoked);
