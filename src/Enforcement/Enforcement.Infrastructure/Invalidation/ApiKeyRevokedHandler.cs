using System.Text.Json;
using Enforcement.Application.Invalidation;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Enforcement.Infrastructure.Invalidation;

public sealed class ApiKeyRevokedHandler(
    IConnectionMultiplexer redis,
    ILogger<ApiKeyRevokedHandler> logger) : IInvalidationHandler
{
    public string EventType => InvalidationEventType.ApiKeyRevoked;

    public async Task HandleAsync(string payload, CancellationToken ct = default)
    {
        var data = JsonSerializer.Deserialize<ApiKeyRevokedPayload>(payload);
        if (data is null)
            return;

        var db = redis.GetDatabase();
        var cacheKey = $"plan:resolution:{data.ApiKeyHash}";

        var deleted = await db.KeyDeleteAsync(cacheKey);

        if (deleted)
            logger.LogInformation("Evicted cache entry for revoked key hash {KeyHash}.", data.ApiKeyHash);
    }

    private sealed record ApiKeyRevokedPayload(string ApiKeyHash);
}
