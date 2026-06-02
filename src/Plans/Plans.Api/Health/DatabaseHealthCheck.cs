using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Plans.Infrastructure.Persistence;

namespace Plans.Api.Health;

/// <summary>
/// Reports the Plans PostgreSQL database as Healthy when a connection can be opened,
/// Unhealthy otherwise. Plans is write-rare but every operation depends on the database,
/// so connectivity is the single meaningful liveness signal for the service.
/// </summary>
public sealed class DatabaseHealthCheck(PlansDbContext dbContext) : IHealthCheck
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
