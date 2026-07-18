using System.Security.Cryptography;
using System.Text;
using Enforcement.Application.Events;
using Enforcement.Application.Quota;
using Enforcement.Application.RateLimit;
using Enforcement.Domain.Check;
using Enforcement.Domain.Events;
using Enforcement.Domain.Quota;

namespace Enforcement.Application.Check;

public sealed class CheckService(
    IKeyResolutionService resolver,
    IRateLimiter rateLimiter,
    IQuotaCounter quotaCounter,
    IUsageEventPublisher eventPublisher)
{
    public async Task<CheckResult> CheckAsync(string apiKey, CancellationToken ct = default)
    {
        var hash = ComputeHash(apiKey);
        var resolution = await resolver.ResolveAsync(hash, ct);

        if (resolution is null)
            return CheckResult.Denied(DenyReason.UnknownKey);

        if (resolution.IsRevoked)
            return CheckResult.Denied(DenyReason.RevokedKey);

        var rateLimit = await rateLimiter.IsAllowedAsync(
            resolution.TenantId,
            resolution.RateLimitCapacity,
            resolution.RefillRatePerSecond,
            ct);

        if (!rateLimit.Allowed)
        {
            await PublishAsync(resolution, allowed: false, DenyReason.RateLimited, ct);
            return CheckResult.Denied(DenyReason.RateLimited);
        }

        var count = await quotaCounter.IncrementAsync(resolution.TenantId, QuotaPeriod.Monthly, ct);
        if (count > resolution.MonthlyQuota)
        {
            await quotaCounter.DecrementAsync(resolution.TenantId, QuotaPeriod.Monthly, ct);
            await PublishAsync(resolution, allowed: false, DenyReason.QuotaExceeded, ct);
            return CheckResult.Denied(DenyReason.QuotaExceeded);
        }

        await PublishAsync(resolution, allowed: true, denyReason: null, ct);
        var counters = new CounterState(
            RateLimitTokensRemaining: rateLimit.TokensRemaining,
            QuotaRemaining: resolution.MonthlyQuota - count);
        return CheckResult.Allowed(resolution, counters);
    }

    private Task PublishAsync(
        KeyResolution resolution,
        bool allowed,
        string? denyReason,
        CancellationToken ct)
    {
        var usageEvent = new UsageEvent(
            EventId: Guid.NewGuid(),
            TenantId: resolution.TenantId,
            PlanId: resolution.PlanId,
            ApiKeyId: resolution.ApiKeyId,
            Allowed: allowed,
            DenyReason: denyReason,
            OccurredAt: DateTimeOffset.UtcNow);

        return eventPublisher.PublishAsync(usageEvent, ct);
    }

    private static string ComputeHash(string apiKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(apiKey));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
