using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Reports;
using Enforcement.Application.Check;
using Enforcement.Domain.Check;
using Enforcement.Infrastructure.Check;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

namespace Benchmarks.Enforcement;

[Config(typeof(SustainedThroughputConfig))]
[MemoryDiagnoser]
public class SustainedThroughputBenchmarks
{
    private const string ApiKey = "benchmark-sustained-api-key-12345";
    private static readonly string KeyHash = BenchmarkHelpers.ComputeHash(ApiKey);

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

        warmupService.ResolveAsync(KeyHash).GetAwaiter().GetResult();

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
        _redis.GetDatabase().KeyDelete($"plan:resolution:{KeyHash}");
        _redis.Dispose();
    }

    // Single request — baseline latency under warm cache
    [Benchmark(Baseline = true, OperationsPerInvoke = 1)]
    public Task CacheHit_Concurrency1()
        => _checkService.CheckAsync(ApiKey);

    // 10 concurrent requests per iteration — light sustained load
    [Benchmark(OperationsPerInvoke = 10)]
    public Task CacheHit_Concurrency10()
        => Task.WhenAll(Enumerable.Range(0, 10).Select(_ => _checkService.CheckAsync(ApiKey)));

    // 50 concurrent requests per iteration — heavy sustained load
    [Benchmark(OperationsPerInvoke = 50)]
    public Task CacheHit_Concurrency50()
        => Task.WhenAll(Enumerable.Range(0, 50).Select(_ => _checkService.CheckAsync(ApiKey)));

    private sealed class SustainedThroughputConfig : ManualConfig
    {
        public SustainedThroughputConfig()
        {
            AddColumnProvider(DefaultColumnProviders.Instance);
            AddColumn(StatisticColumn.P50);
            AddColumn(StatisticColumn.P95);
            AddColumn(StatisticColumn.P100);
            AddExporter(BenchmarkDotNet.Exporters.MarkdownExporter.GitHub);

            // Long enough warmup + enough iterations for stable percentiles
            AddJob(Job.Default
                .WithWarmupCount(3)
                .WithMinIterationCount(15)
                .WithMaxIterationCount(30));
        }
    }
}
