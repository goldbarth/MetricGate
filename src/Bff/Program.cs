using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Bff.Health;

var builder = WebApplication.CreateBuilder(args);

// Liveness only for now: the BFF has no downstream dependencies yet. Duende session
// state (#63), the OIDC flow (#64), and the Plans forward (#68) each add their own
// readiness checks here as they land.
builder.Services.AddHealthChecks();

var app = builder.Build();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
});

app.Run();
