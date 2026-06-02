using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Enforcement.Api.Health;

/// <summary>
/// Probes the Plans service's own <c>/health</c> endpoint over HTTP. Reported as Degraded
/// (not Unhealthy) when Plans is unreachable or unhealthy: Enforcement serves cache-miss
/// resolutions from stale cache when Plans is down, so the service stays usable. Uses a
/// dedicated typed <see cref="HttpClient"/> pointed at the Plans base URL.
/// </summary>
public sealed class PlansHealthCheck(HttpClient httpClient) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await httpClient.GetAsync("/health", cancellationToken);

            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy("Plans reachable.")
                : HealthCheckResult.Degraded($"Plans returned {(int)response.StatusCode}; serving from cache.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Degraded("Plans unreachable; serving from cache.", ex);
        }
    }
}
