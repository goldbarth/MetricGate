using System.Security.Cryptography;
using System.Text;
using BenchmarkDotNet.Attributes;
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
using Enforcement.Infrastructure.Check;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

namespace Benchmarks.Enforcement;

[Config(typeof(PercentileConfig))]
[MemoryDiagnoser]
public class CheckBenchmarks
{
    private const string HitApiKey = "benchmark-hit-api-key-abc123";
    private const string MissApiKey = "benchmark-miss-api-key-xyz999";

    private static readonly string HitKeyHash = ComputeHash(HitApiKey);
    private static readonly string MissKeyHash = ComputeHash(MissApiKey);

    private static readonly KeyResolution FixedResolution = new(
        TenantId: Guid.Parse("11111111-1111-1111-1111-111111111111"),
        PlanId: Guid.Parse("22222222-2222-2222-2222-222222222222"),
        PlanName: "Pro",
        MonthlyQuota: 100_000,
        RateLimitCapacity: 100,
        RefillRatePerSecond: 10.0,
        IsRevoked: false);

    private IConnectionMultiplexer _redis = null!;
    private CheckService _checkService = null!;

    [GlobalSetup]
    public void Setup()
    {
        _redis = ConnectionMultiplexer.Connect("localhost:6379");

        var warmupService = new RedisKeyResolutionService(
            _redis,
            new FixedResolutionPlansClient(),
            NullLogger<RedisKeyResolutionService>.Instance);

        warmupService.ResolveAsync(HitKeyHash).GetAwaiter().GetResult();

        _checkService = new CheckService(
            new RedisKeyResolutionService(
                _redis,
                new NullPlansClient(),
                NullLogger<RedisKeyResolutionService>.Instance),
            new NullRateLimiter(),
            new NullQuotaCounter(),
            new NullUsageEventPublisher());
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        var db = _redis.GetDatabase();
        db.KeyDelete($"plan:resolution:{HitKeyHash}");
        db.KeyDelete($"plan:resolution:{MissKeyHash}");
        _redis.Dispose();
    }

    [Benchmark]
    public Task<CheckResult> CacheHit() => _checkService.CheckAsync(HitApiKey);

    [Benchmark]
    public Task<CheckResult> CacheMiss() => _checkService.CheckAsync(MissApiKey);

    private static string ComputeHash(string apiKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(apiKey));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private sealed class FixedResolutionPlansClient : IPlansClient
    {
        public Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default)
            => Task.FromResult<KeyResolution?>(FixedResolution);
    }

    private sealed class NullPlansClient : IPlansClient
    {
        public Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default)
            => Task.FromResult<KeyResolution?>(null);
    }

    private sealed class NullRateLimiter : IRateLimiter
    {
        public Task<bool> IsAllowedAsync(Guid tenantId, int capacity, double refillRatePerSecond, CancellationToken ct = default)
            => Task.FromResult(true);
    }

    private sealed class NullQuotaCounter : IQuotaCounter
    {
        public Task<long> IncrementAsync(Guid tenantId, QuotaPeriod period, CancellationToken ct = default)
            => Task.FromResult(1L);

        public Task DecrementAsync(Guid tenantId, QuotaPeriod period, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class NullUsageEventPublisher : IUsageEventPublisher
    {
        public Task PublishAsync(UsageEvent usageEvent, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class PercentileConfig : ManualConfig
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
}
