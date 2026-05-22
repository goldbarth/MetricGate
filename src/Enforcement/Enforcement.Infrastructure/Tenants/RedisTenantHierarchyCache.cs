using System.Text.Json;
using Enforcement.Application.Tenants;
using Enforcement.Domain.Tenants;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Enforcement.Infrastructure.Tenants;

public sealed class RedisTenantHierarchyCache(
    IConnectionMultiplexer redis,
    IPlansHierarchyClient plansClient,
    ILogger<RedisTenantHierarchyCache> logger) : ITenantHierarchyCache
{
    private static readonly TimeSpan ValueTtl = TimeSpan.FromHours(1);
    private static readonly TimeSpan TagSetTtl = TimeSpan.FromHours(2);

    public async Task<TenantHierarchy?> GetAsync(Guid tenantId, CancellationToken ct = default)
    {
        var db = redis.GetDatabase();
        var hierarchyKey = $"tenant:hierarchy:{tenantId}";
        var subtreeKey = $"tenant:subtree:{tenantId}";

        var results = await db.StringGetAsync([hierarchyKey, subtreeKey]);
        if (results[0].HasValue && results[1].HasValue)
        {
            var parentChain = JsonSerializer.Deserialize<List<Guid>>((string)results[0]!);
            var subtree = JsonSerializer.Deserialize<HashSet<Guid>>((string)results[1]!);

            if (parentChain is not null && subtree is not null)
                return new TenantHierarchy(tenantId, parentChain, subtree);
        }

        logger.LogInformation(
            "Hierarchy cache miss for tenant {TenantId}. Falling back to Plans.",
            tenantId);

        try
        {
            var hierarchy = await plansClient.GetAsync(tenantId, ct);
            if (hierarchy is null)
                return null;

            await SetAsync(db, tenantId, hierarchyKey, subtreeKey, hierarchy);
            return hierarchy;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Plans unavailable for tenant hierarchy {TenantId}.",
                tenantId);
            return null;
        }
    }

    private static async Task SetAsync(
        IDatabase db,
        Guid tenantId,
        string hierarchyKey,
        string subtreeKey,
        TenantHierarchy hierarchy)
    {
        var tagKey = $"tag:tenant:{tenantId}";

        var batch = db.CreateBatch();
        var setHierarchyTask = batch.StringSetAsync(
            hierarchyKey,
            JsonSerializer.Serialize(hierarchy.ParentChain),
            ValueTtl);
        var setSubtreeTask = batch.StringSetAsync(
            subtreeKey,
            JsonSerializer.Serialize(hierarchy.Subtree),
            ValueTtl);
        var tagHierarchyTask = batch.SetAddAsync(tagKey, hierarchyKey);
        var tagSubtreeTask = batch.SetAddAsync(tagKey, subtreeKey);
        var tagExpireTask = batch.KeyExpireAsync(tagKey, TagSetTtl);
        batch.Execute();

        await Task.WhenAll(setHierarchyTask, setSubtreeTask, tagHierarchyTask, tagSubtreeTask, tagExpireTask);
    }
}
