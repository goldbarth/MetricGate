using System.Text.Json;
using Enforcement.Application.Check;
using Enforcement.Domain.Check;
using Enforcement.Infrastructure.Check;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Tests.Enforcement.Integration.Cache;

public sealed class KeyResolutionCacheTests : IAsyncLifetime
{
    private const string KeyHash = "aabbccdd1122334455667788aabbccdd1122334455667788aabbccdd11223344";

    private readonly RedisContainer _container = new RedisBuilder("redis:7-alpine").Build();
    private IConnectionMultiplexer _redis = null!;

    private static readonly KeyResolution Resolution = new(
        ApiKeyId: Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
        TenantId: Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
        PlanId: Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
        PlanName: "Pro",
        MonthlyQuota: 10_000,
        RateLimitCapacity: 100,
        RefillRatePerSecond: 10.0,
        IsRevoked: false);

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        _redis = await ConnectionMultiplexer.ConnectAsync(_container.GetConnectionString());
    }

    public async ValueTask DisposeAsync()
    {
        _redis.Dispose();
        await _container.DisposeAsync();
    }

    // ── Cache population ──

    [Fact]
    public async Task ResolveAsync_CacheEmpty_FetchesFromPlansAndCachesResult()
    {
        var plansClient = new CountingPlansClient(Resolution);
        var sut = BuildSut(plansClient);

        var first = await sut.ResolveAsync(KeyHash);
        var second = await sut.ResolveAsync(KeyHash);

        first.ShouldNotBeNull();
        first.TenantId.ShouldBe(Resolution.TenantId);
        second!.TenantId.ShouldBe(Resolution.TenantId);
        plansClient.CallCount.ShouldBe(1); // second call served from cache
    }

    // ── Plans unavailable ──

    [Fact]
    public async Task ResolveAsync_PlansUnavailable_CacheEmpty_ReturnsNull()
    {
        var sut = BuildSut(new ThrowingPlansClient());

        var result = await sut.ResolveAsync(KeyHash);

        result.ShouldBeNull();
    }

    // ── Stale cache ──

    [Fact]
    public async Task ResolveAsync_StaleCache_PlansAvailable_ReturnsFreshResult()
    {
        await WriteStaleCacheEntryAsync(KeyHash, Resolution);
        var freshResolution = Resolution with { PlanName = "Enterprise" };
        var sut = BuildSut(new CountingPlansClient(freshResolution));

        var result = await sut.ResolveAsync(KeyHash);

        result.ShouldNotBeNull();
        result!.PlanName.ShouldBe("Enterprise");
    }

    [Fact]
    public async Task ResolveAsync_StaleCache_PlansUnavailable_ReturnsStaleResult()
    {
        await WriteStaleCacheEntryAsync(KeyHash, Resolution);
        var sut = BuildSut(new ThrowingPlansClient());

        var result = await sut.ResolveAsync(KeyHash);

        result.ShouldNotBeNull();
        result!.TenantId.ShouldBe(Resolution.TenantId);
    }

    // ── Helpers ──

    private RedisKeyResolutionService BuildSut(IPlansClient plansClient) =>
        new(_redis, plansClient, NullLogger<RedisKeyResolutionService>.Instance);

    private async Task WriteStaleCacheEntryAsync(string keyHash, KeyResolution resolution)
    {
        var db = _redis.GetDatabase();
        var cacheKey = $"plan:resolution:{keyHash}";
        var staleEntry = new { Resolution = resolution, CachedAt = DateTime.UtcNow.AddMinutes(-10) };
        await db.StringSetAsync(cacheKey, JsonSerializer.Serialize(staleEntry), TimeSpan.FromMinutes(10));
    }

    private sealed class CountingPlansClient(KeyResolution resolution) : IPlansClient
    {
        public int CallCount { get; private set; }

        public Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default)
        {
            CallCount++;
            return Task.FromResult<KeyResolution?>(resolution);
        }
    }

    private sealed class ThrowingPlansClient : IPlansClient
    {
        public Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default) =>
            throw new HttpRequestException("Plans service unavailable");
    }
}
