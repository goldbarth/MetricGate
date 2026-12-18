using System.Reflection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Enforcement.Api.Endpoints;
using Enforcement.Api.Exceptions;
using Enforcement.Api.Health;
using Enforcement.Api.Observability;
using Enforcement.Application;
using Enforcement.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

var keycloak = builder.Configuration.GetSection("Keycloak");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = keycloak["Authority"];
        options.Audience = keycloak["Audience"];
        options.RequireHttpsMetadata = keycloak.GetValue<bool>("RequireHttpsMetadata");
    });

builder.Services.AddAuthorization();

builder.Services
    .AddApplication(builder.Configuration)
    .AddInfrastructure(builder.Configuration);

builder.Services.AddObservability(builder.Configuration);

var plansBaseUrl = builder.Configuration["PlansClient:BaseUrl"]
    ?? throw new InvalidOperationException("PlansClient:BaseUrl is not configured.");
builder.Services.AddHttpClient<PlansHealthCheck>(client => client.BaseAddress = new Uri(plansBaseUrl));

// ApiDescription.Server hosts the API in GetDocument.Insider to discover its routes.
if (Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider")
{
    builder.Services.RemoveAll<IHostedService>();
}

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database")
    .AddCheck<RedisHealthCheck>("redis")
    .AddCheck<PlansHealthCheck>("plans");

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<NotFoundExceptionHandler>();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
}).AllowAnonymous();

// OpenAPI document at /openapi/v1.json; Scalar interactive API reference at /scalar.
app.MapOpenApi();
app.MapScalarApiReference();

app.MapCheckEndpoints();

app.Run();

public partial class Program;
