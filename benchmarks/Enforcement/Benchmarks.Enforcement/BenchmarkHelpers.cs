using System.Security.Cryptography;
using System.Text;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Reports;
using Enforcement.Application.Check;
using Enforcement.Application.Events;
using Enforcement.Application.Quota;
using Enforcement.Application.RateLimit;
using Enforcement.Domain.Check;
using Enforcement.Domain.Events;
using Enforcement.Domain.Quota;

namespace Benchmarks.Enforcement;

internal static class BenchmarkHelpers
{
    public static readonly KeyResolution FixedResolution = new(
        ApiKeyId: Guid.Parse("44444444-4444-4444-4444-444444444444"),
        TenantId: Guid.Parse("11111111-1111-1111-1111-111111111111"),
        PlanId: Guid.Parse("22222222-2222-2222-2222-222222222222"),
        PlanName: "Pro",
        MonthlyQuota: 100_000,
        RateLimitCapacity: 100,
        RefillRatePerSecond: 10.0,
        IsRevoked: false);

    public static string ComputeHash(string apiKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(apiKey));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

internal sealed class FixedResolutionPlansClient : IPlansClient
{
    public Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default)
        => Task.FromResult<KeyResolution?>(BenchmarkHelpers.FixedResolution);
}

internal sealed class NullPlansClient : IPlansClient
{
    public Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default)
        => Task.FromResult<KeyResolution?>(null);
}

internal sealed class NullRateLimiter : IRateLimiter
{
    public Task<RateLimitResult> IsAllowedAsync(Guid tenantId, int capacity, double refillRatePerSecond, CancellationToken ct = default)
        => Task.FromResult(new RateLimitResult(Allowed: true, TokensRemaining: capacity));
}

internal sealed class NullQuotaCounter : IQuotaCounter
{
    public Task<long> IncrementAsync(Guid tenantId, QuotaPeriod period, CancellationToken ct = default)
        => Task.FromResult(1L);

    public Task DecrementAsync(Guid tenantId, QuotaPeriod period, CancellationToken ct = default)
        => Task.CompletedTask;
}

internal sealed class NullUsageEventPublisher : IUsageEventPublisher
{
    public Task PublishAsync(UsageEvent usageEvent, CancellationToken ct = default)
        => Task.CompletedTask;
}

internal sealed class PercentileConfig : ManualConfig
{
    public PercentileConfig()
    {
        AddColumnProvider(DefaultColumnProviders.Instance);
        AddColumn(StatisticColumn.P50);
        AddColumn(StatisticColumn.P95);
        AddColumn(StatisticColumn.P100);
        AddExporter(BenchmarkDotNet.Exporters.MarkdownExporter.GitHub);
    }
}
