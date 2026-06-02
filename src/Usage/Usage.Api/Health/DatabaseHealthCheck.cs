using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Usage.Infrastructure.Persistence;

namespace Usage.Api.Health;

/// <summary>
/// Reports the Usage PostgreSQL database as Healthy when a connection can be opened,
/// Unhealthy otherwise. Usage is write-heavy on ingest and every consumed event is
/// persisted here, so connectivity is the service's hard liveness signal.
/// </summary>
public sealed class DatabaseHealthCheck(UsageDbContext dbContext) : IHealthCheck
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
