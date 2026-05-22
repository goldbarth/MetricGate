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
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    public async Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default)
    {
        var db = redis.GetDatabase();
        var cacheKey = $"plan:resolution:{apiKeyHash}";

        var cached = await db.StringGetAsync(cacheKey);
        if (cached.HasValue)
            return JsonSerializer.Deserialize<KeyResolution>((string)cached!);

        logger.LogInformation("Cache miss for key hash {KeyHash}. Falling back to Plans.", apiKeyHash);

        var resolution = await plansClient.ResolveAsync(apiKeyHash, ct);
        if (resolution is null)
            return null;

        await db.StringSetAsync(
            cacheKey,
            JsonSerializer.Serialize(resolution),
            Ttl);

        return resolution;
    }
}
