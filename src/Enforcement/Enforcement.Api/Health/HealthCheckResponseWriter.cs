using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Enforcement.Api.Health;

/// <summary>
/// Writes a health report as JSON: the overall status plus each individual check's
/// status and description. The endpoint's HTTP status code encodes Healthy/Degraded (200)
/// vs Unhealthy (503); this body exposes the per-check breakdown to operators and probes.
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
