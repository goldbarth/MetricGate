using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Plans.Api.Health;

/// <summary>
/// Writes a health report as JSON: the overall status plus each individual check's
/// status and description. The endpoint's HTTP status code already encodes Healthy (200)
/// vs Degraded/Unhealthy (503); this body makes the per-check breakdown visible to
/// operators and to Docker Compose health probes.
/// </summary>
public static class HealthCheckResponseWriter
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";

        var payload = new
        {
            status = report.Status.ToString(),
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                description = entry.Value.Description,
            }),
        };

        return context.Response.WriteAsync(JsonSerializer.Serialize(payload, SerializerOptions));
    }
}
