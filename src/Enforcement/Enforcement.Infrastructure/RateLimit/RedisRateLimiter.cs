using System.Globalization;
using System.Reflection;
using Enforcement.Application.RateLimit;
using StackExchange.Redis;

namespace Enforcement.Infrastructure.RateLimit;

public sealed class RedisRateLimiter : IRateLimiter
{
    private static readonly TimeSpan BucketTtl = TimeSpan.FromHours(1);
    private static readonly string ScriptText = LoadScript();

    private readonly IConnectionMultiplexer _redis;
    private volatile string? _scriptSha;

    public RedisRateLimiter(IConnectionMultiplexer redis)
    {
        _redis = redis;
    }

    public async Task<RateLimitResult> IsAllowedAsync(
        Guid tenantId,
        int capacity,
        double refillRatePerSecond,
        CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = (RedisKey)$"ratelimit:bucket:{tenantId}";
        RedisValue[] args =
        [
            capacity,
            refillRatePerSecond,
            (long)BucketTtl.TotalMilliseconds
        ];

        var result = await EvalAsync(db, key, args);
        var values = (RedisResult[])result!;
        var allowed = (long)values[0] == 1L;
        var tokensRemaining = double.Parse((string)values[1]!, CultureInfo.InvariantCulture);
        return new RateLimitResult(allowed, tokensRemaining);
    }

    private async Task<RedisResult> EvalAsync(IDatabase db, RedisKey key, RedisValue[] args)
    {
        var sha = _scriptSha;
        if (sha is not null)
        {
            try
            {
                return await db.ScriptEvaluateAsync(sha, [key], args);
            }
            catch (RedisServerException ex) when (ex.Message.StartsWith("NOSCRIPT"))
            {
                // Script was flushed from Redis (e.g. restart). Fall through to EVAL + reload.
                _scriptSha = null;
            }
        }

        var result = await db.ScriptEvaluateAsync(ScriptText, [key], args);
        _scriptSha = await LoadScriptShaAsync();
        return result;
    }

    private async Task<string> LoadScriptShaAsync()
    {
        var server = _redis.GetServers().First(s => s.IsConnected);
        var shaBytes = await server.ScriptLoadAsync(ScriptText);
        return Convert.ToHexString(shaBytes).ToLowerInvariant();
    }

    private static string LoadScript()
    {
        var assembly = Assembly.GetExecutingAssembly();
        const string resourceName = "Enforcement.Infrastructure.scripts.token-bucket.lua";
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
