using System.Text.Json;
using Enforcement.Application.Invalidation;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Enforcement.Infrastructure.Invalidation;

public sealed class PlanUpdatedHandler(
    IConnectionMultiplexer redis,
    ILogger<PlanUpdatedHandler> logger) : IInvalidationHandler
{
    public string EventType => InvalidationEventType.PlanUpdated;

    public async Task HandleAsync(string payload, CancellationToken ct = default)
    {
        var data = JsonSerializer.Deserialize<PlanUpdatedPayload>(payload);
        if (data is null)
            return;

        var db = redis.GetDatabase();
        var tagKey = $"tag:plan:{data.PlanId}";

        var members = await db.SetMembersAsync(tagKey);
        if (members.Length == 0)
            return;

        var keys = members.Select(m => (RedisKey)(string)m!).Append(tagKey).ToArray();
        await db.KeyDeleteAsync(keys);

        logger.LogInformation(
            "Evicted {Count} cache entries for plan {PlanId}.",
            members.Length,
            data.PlanId);
    }

    private sealed record PlanUpdatedPayload(Guid PlanId);
}
