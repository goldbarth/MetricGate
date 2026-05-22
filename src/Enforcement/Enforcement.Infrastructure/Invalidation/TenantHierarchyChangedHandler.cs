using System.Text.Json;
using Enforcement.Application.Invalidation;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Enforcement.Infrastructure.Invalidation;

public sealed class TenantHierarchyChangedHandler(
    IConnectionMultiplexer redis,
    ILogger<TenantHierarchyChangedHandler> logger) : IInvalidationHandler
{
    public string EventType => InvalidationEventType.TenantHierarchyChanged;

    public async Task HandleAsync(string payload, CancellationToken ct = default)
    {
        var data = JsonSerializer.Deserialize<TenantHierarchyChangedPayload>(payload);
        if (data is null)
            return;

        var db = redis.GetDatabase();
        var tagKey = $"tag:tenant:{data.TenantId}";

        var members = await db.SetMembersAsync(tagKey);
        if (members.Length == 0)
            return;

        var keys = members.Select(m => (RedisKey)(string)m!).Append(tagKey).ToArray();
        await db.KeyDeleteAsync(keys);

        logger.LogInformation(
            "Evicted {Count} cache entries for tenant {TenantId} after hierarchy change.",
            members.Length,
            data.TenantId);
    }

    private sealed record TenantHierarchyChangedPayload(Guid TenantId);
}
