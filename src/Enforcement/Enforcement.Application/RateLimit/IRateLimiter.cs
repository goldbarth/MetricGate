namespace Enforcement.Application.RateLimit;

public interface IRateLimiter
{
    Task<bool> IsAllowedAsync(Guid tenantId, int capacity, double refillRatePerSecond, CancellationToken ct = default);
}
