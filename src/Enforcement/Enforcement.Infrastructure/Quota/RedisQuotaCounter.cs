using Enforcement.Application.Quota;
using Enforcement.Domain.Quota;
using StackExchange.Redis;

namespace Enforcement.Infrastructure.Quota;

public sealed class RedisQuotaCounter(IConnectionMultiplexer redis) : IQuotaCounter
{
    // INCR + PEXPIRE atomic: set TTL only on key creation (current == 1)
    // so window expiry is never reset by subsequent increments.
    private const string IncrScript = """
        local current = redis.call('INCR', KEYS[1])
        if current == 1 then
            redis.call('PEXPIRE', KEYS[1], ARGV[1])
        end
        return current
        """;

    public async Task<long> IncrementAsync(Guid tenantId, QuotaPeriod period, CancellationToken ct = default)
    {
        var db = redis.GetDatabase();
        var window = QuotaWindowCalculator.Calculate(period, DateTime.UtcNow);
        var key = BuildKey(tenantId, period, window.KeySegment);
        var ttlMs = (long)window.Ttl.TotalMilliseconds;

        var result = await db.ScriptEvaluateAsync(IncrScript, [(RedisKey)key], [(RedisValue)ttlMs]);
        return (long)result;
    }

    public async Task DecrementAsync(Guid tenantId, QuotaPeriod period, CancellationToken ct = default)
    {
        var db = redis.GetDatabase();
        var window = QuotaWindowCalculator.Calculate(period, DateTime.UtcNow);
        var key = BuildKey(tenantId, period, window.KeySegment);

        await db.StringDecrementAsync(key);
    }

    private static string BuildKey(Guid tenantId, QuotaPeriod period, string windowSegment) =>
        $"quota:counter:{tenantId}:{period.ToString().ToLowerInvariant()}:{windowSegment}";
}
