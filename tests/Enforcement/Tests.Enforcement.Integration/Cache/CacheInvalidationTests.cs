using System.Text.Json;
using Enforcement.Infrastructure.Invalidation;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Tests.Enforcement.Integration.Cache;

public sealed class CacheInvalidationTests : IAsyncLifetime
{
    private readonly RedisContainer _container = new RedisBuilder("redis:7-alpine").Build();
    private IConnectionMultiplexer _redis = null!;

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

    // ── PlanUpdatedHandler ──

    [Fact]
    public async Task PlanUpdated_EvictsAllCacheKeysTaggedWithPlan()
    {
        var db = _redis.GetDatabase();
        var planId = Guid.NewGuid();
        var tagKey = $"tag:plan:{planId}";
        var cacheKey1 = "plan:resolution:aabbcc";
        var cacheKey2 = "plan:resolution:ddeeff";

        await db.StringSetAsync(cacheKey1, "v1");
        await db.StringSetAsync(cacheKey2, "v2");
        await db.SetAddAsync(tagKey, [cacheKey1, cacheKey2]);

        var handler = new PlanUpdatedHandler(_redis, NullLogger<PlanUpdatedHandler>.Instance);
        await handler.HandleAsync(JsonSerializer.Serialize(new { PlanId = planId }));

        (await db.KeyExistsAsync(cacheKey1)).ShouldBeFalse();
        (await db.KeyExistsAsync(cacheKey2)).ShouldBeFalse();
        (await db.KeyExistsAsync(tagKey)).ShouldBeFalse();
    }

    // ── ApiKeyRevokedHandler ──

    [Fact]
    public async Task ApiKeyRevoked_EvictsSpecificCacheKey()
    {
        var db = _redis.GetDatabase();
        const string keyHash = "deadbeefdeadbeefdeadbeefdeadbeef";
        var cacheKey = $"plan:resolution:{keyHash}";

        await db.StringSetAsync(cacheKey, "some-value");

        var handler = new ApiKeyRevokedHandler(_redis, NullLogger<ApiKeyRevokedHandler>.Instance);
        await handler.HandleAsync(JsonSerializer.Serialize(new { ApiKeyHash = keyHash }));

        (await db.KeyExistsAsync(cacheKey)).ShouldBeFalse();
    }

    // ── TenantHierarchyChangedHandler ──

    [Fact]
    public async Task TenantHierarchyChanged_EvictsAllTaggedKeysAndTagSet()
    {
        var db = _redis.GetDatabase();
        var tenantId = Guid.NewGuid();
        var tagKey = $"tag:tenant:{tenantId}";
        var cacheKeys = new[] { "plan:resolution:aa", "plan:resolution:bb", "plan:resolution:cc" };

        foreach (var key in cacheKeys)
            await db.StringSetAsync(key, "value");
        await db.SetAddAsync(tagKey, cacheKeys.Select(k => (RedisValue)k).ToArray());

        var handler = new TenantHierarchyChangedHandler(_redis, NullLogger<TenantHierarchyChangedHandler>.Instance);
        await handler.HandleAsync(JsonSerializer.Serialize(new { TenantId = tenantId }));

        foreach (var key in cacheKeys)
            (await db.KeyExistsAsync(key)).ShouldBeFalse();
        (await db.KeyExistsAsync(tagKey)).ShouldBeFalse();
    }
}
