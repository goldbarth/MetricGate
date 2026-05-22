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

        var cached = await db.StringGetAsync(cacheKey);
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
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Plans unavailable for key hash {KeyHash}. Serving stale cache and extending TTL.",
                apiKeyHash);

            await db.KeyExpireAsync(cacheKey, StaleTtlExtension);
            return stale.Resolution;
        }
    }

    private async Task<KeyResolution?> FetchAndCacheAsync(
        IDatabase db,
        string cacheKey,
        string apiKeyHash,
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
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Plans unavailable for key hash {KeyHash}. No cached entry to fall back to.",
                apiKeyHash);
            return null;
        }
    }

    private static async Task SetAsync(IDatabase db, string cacheKey, KeyResolution resolution)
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

    private sealed record CachedEntry(KeyResolution Resolution, DateTime CachedAt);
}
