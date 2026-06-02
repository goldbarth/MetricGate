using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Enforcement.Infrastructure.Persistence;

namespace Enforcement.Api.Health;

/// <summary>
/// Reports the Enforcement PostgreSQL database as Healthy when a connection can be opened,
/// Unhealthy otherwise. The database backs the usage-event outbox; losing it is a hard
/// failure (no degraded fallback), so it is the service's liveness signal.
/// </summary>
public sealed class DatabaseHealthCheck(EnforcementDbContext dbContext) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await dbContext.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy("Database reachable.")
                : HealthCheckResult.Unhealthy("Database not reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database connectivity check failed.", ex);
        }
    }
}
