using BenchmarkDotNet.Attributes;
using Enforcement.Application.Check;
using Enforcement.Domain.Check;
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

    private static readonly string HitKeyHash = BenchmarkHelpers.ComputeHash(HitApiKey);
    private static readonly string MissKeyHash = BenchmarkHelpers.ComputeHash(MissApiKey);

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
}
