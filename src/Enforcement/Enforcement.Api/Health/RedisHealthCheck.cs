using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace Enforcement.Api.Health;

/// <summary>
/// Pings Redis, which backs the hot-path quota counters and rate-limit token buckets.
/// Reported as Degraded (not Unhealthy) when unreachable: per the failure-mode design,
/// Enforcement degrades to direct Plans calls rather than failing outright, so the service
/// is still alive — just operating without its cache.
/// </summary>
public sealed class RedisHealthCheck(IConnectionMultiplexer connection) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await connection.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy("Redis reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Degraded("Redis unreachable; degrading to direct Plans calls.", ex);
        }
    }
}
