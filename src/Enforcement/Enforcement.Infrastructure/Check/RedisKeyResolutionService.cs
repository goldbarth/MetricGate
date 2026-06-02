using System.Text.Json;
using Enforcement.Application.Check;
using Enforcement.Domain.Check;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Enforcement.Infrastructure.Check;

public sealed class RedisKeyResolutionService(
    IConnectionMultiplexer redis,
    IPlansClient plansClient,
    ILogger<RedisKeyResolutionService> logger) : IKeyResolutionService
{
    private static readonly TimeSpan LogicalTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PhysicalTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan TagSetTtl = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan StaleTtlExtension = TimeSpan.FromMinutes(5);

    public async Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default)
    {
        var db = redis.GetDatabase();
        var cacheKey = $"plan:resolution:{apiKeyHash}";

        RedisValue cached;
        try
        {
            cached = await db.StringGetAsync(cacheKey);
        }
        catch (RedisException ex)
        {
            // Redis unavailable: degrade to a direct Plans call and skip caching, rather than
            // failing the check. The hot path keeps working without the cache (cold latency).
            logger.LogWarning(ex,
                "Redis unavailable for key hash {KeyHash}. Degrading to direct Plans call.", apiKeyHash);
            return await ResolveFromPlansAsync(apiKeyHash, ct);
        }

        if (cached.HasValue)
        {
            var entry = JsonSerializer.Deserialize<CachedEntry>((string)cached!);
            if (entry is not null)
            {
                var age = DateTime.UtcNow - entry.CachedAt;
                if (age < LogicalTtl)
                    return entry.Resolution;

                return await RefreshOrExtendAsync(db, cacheKey, apiKeyHash, entry, ct);
            }
        }

        logger.LogInformation("Cache miss for key hash {KeyHash}. Falling back to Plans.", apiKeyHash);
        return await FetchAndCacheAsync(db, cacheKey, apiKeyHash, ct);
    }

    private async Task<KeyResolution?> RefreshOrExtendAsync(
        IDatabase db,
        string cacheKey,
        string apiKeyHash,
        CachedEntry stale,
        CancellationToken ct)
    {
        try
        {
            var resolution = await plansClient.ResolveAsync(apiKeyHash, ct);
            if (resolution is null)
                return null;

            await SetAsync(db, cacheKey, resolution);
            return resolution;
        }
        catch (Exception ex) when (ex is not RedisException)
        {
            // Plans is down (cache write is best-effort and never throws): serve the stale
            // entry and extend its TTL so we keep answering until Plans recovers.
            logger.LogWarning(ex,
                "Plans unavailable for key hash {KeyHash}. Serving stale cache and extending TTL.",
                apiKeyHash);

            try
            {
                await db.KeyExpireAsync(cacheKey, StaleTtlExtension);
            }
            catch (RedisException expireEx)
            {
                logger.LogWarning(expireEx, "Failed to extend stale TTL for {CacheKey}.", cacheKey);
            }

            return stale.Resolution;
        }
    }

    private async Task<KeyResolution?> FetchAndCacheAsync(
        IDatabase db,
        string cacheKey,
        string apiKeyHash,
        CancellationToken ct)
    {
        var resolution = await ResolveFromPlansAsync(apiKeyHash, ct);
        if (resolution is null)
            return null;

        await SetAsync(db, cacheKey, resolution);
        return resolution;
    }

    private async Task<KeyResolution?> ResolveFromPlansAsync(string apiKeyHash, CancellationToken ct)
    {
        try
        {
            return await plansClient.ResolveAsync(apiKeyHash, ct);
        }
        catch (Exception ex)
        {
            // No cache entry to fall back to (cold miss or Redis down) and Plans is also
            // unreachable: there is nothing to serve, so deny rather than throw.
            logger.LogWarning(ex,
                "Plans unavailable for key hash {KeyHash} with no cache fallback.", apiKeyHash);
            return null;
        }
    }

    private async Task SetAsync(IDatabase db, string cacheKey, KeyResolution resolution)
    {
        // Cache writes are best-effort: a Redis failure here must not drop a valid Plans
        // resolution, so swallow Redis errors and let the caller return the result uncached.
        try
        {
            var entry = new CachedEntry(resolution, DateTime.UtcNow);
            var planTagKey = $"tag:plan:{resolution.PlanId}";
            var tenantTagKey = $"tag:tenant:{resolution.TenantId}";

            var batch = db.CreateBatch();
            var setTask = batch.StringSetAsync(cacheKey, JsonSerializer.Serialize(entry), PhysicalTtl);
            var planTagAddTask = batch.SetAddAsync(planTagKey, cacheKey);
            var planTagExpireTask = batch.KeyExpireAsync(planTagKey, TagSetTtl);
            var tenantTagAddTask = batch.SetAddAsync(tenantTagKey, cacheKey);
            var tenantTagExpireTask = batch.KeyExpireAsync(tenantTagKey, TagSetTtl);
            batch.Execute();

            await Task.WhenAll(setTask, planTagAddTask, planTagExpireTask, tenantTagAddTask, tenantTagExpireTask);
        }
        catch (RedisException ex)
        {
            logger.LogWarning(ex, "Failed to write cache entry for {CacheKey}; continuing without caching.", cacheKey);
        }
    }

    private sealed record CachedEntry(KeyResolution Resolution, DateTime CachedAt);
}
