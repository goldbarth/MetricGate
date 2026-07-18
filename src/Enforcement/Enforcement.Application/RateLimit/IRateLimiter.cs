namespace Enforcement.Application.RateLimit;

public interface IRateLimiter
{
    Task<RateLimitResult> IsAllowedAsync(Guid tenantId, int capacity, double refillRatePerSecond, CancellationToken ct = default);
}
