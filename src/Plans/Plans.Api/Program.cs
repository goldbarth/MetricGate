using System.Reflection;
using System.Text;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Plans.Api;
using Plans.Api.Auth;
using Plans.Api.Endpoints;
using Plans.Api.Exceptions;
using Plans.Api.Health;
using Plans.Api.Observability;
using Plans.Application;
using Plans.Infrastructure;
using Plans.Infrastructure.Persistence;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

var keycloak = builder.Configuration.GetSection("Keycloak");
var internalSecret = builder.Configuration["Internal:JwtSecret"];

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = keycloak["Authority"];
        options.Audience = keycloak["Audience"];
        options.RequireHttpsMetadata = keycloak.GetValue<bool>("RequireHttpsMetadata");
    })
    .AddJwtBearer(AuthSchemes.Internal, options =>
    {
        // Validates the shared HS256 token minted by a trusted internal service. Two callers
        // hold the secret: Enforcement (issuer "enforcement", #64/ADR-009) for the cache-miss
        // resolve path, and the BFF (issuer "bff", #168/ADR-010) for its edge to Plans. Both
        // are legitimate Internal-scheme callers; the issuer is validated against that set.
        // Symmetric key, no metadata/authority. Raw JWT claim names are kept so "sub"
        // identifies which service called.
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuers = ["enforcement", "bff"],
            ValidateAudience = true,
            ValidAudience = "plans",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(internalSecret ?? string.Empty)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });

builder.Services.AddMetricGatePolicies().AddTenantSubtreeHandler();

builder.Services.AddTransient<IClaimsTransformation, KeycloakRolesClaimsTransformation>();

builder.Services
    .AddApplication(builder.Configuration)
    .AddInfrastructure(builder.Configuration);

builder.Services.AddObservability(builder.Configuration);

// ApiDescription.Server hosts the API in GetDocument.Insider to discover its routes.
var generatingOpenApi = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
if (generatingOpenApi)
{
    builder.Services.RemoveAll<IHostedService>();
}

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database");

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<NotFoundExceptionHandler>();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

builder.Services.AddOpenApi();

var app = builder.Build();

// In Development, apply EF migrations on startup so `docker compose up` / a local run yields a ready
// schema without a manual `dotnet ef database update` (#190). Production keeps schema changes an
// explicit, reviewed deployment step — never an implicit app-startup side effect.
if (app.Environment.IsDevelopment() && !generatingOpenApi)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PlansDbContext>();
    await db.Database.MigrateAsync();
    await DevDataSeeder.EnsureSeededAsync(db);
}

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
}).AllowAnonymous();

// OpenAPI document at /openapi/v1.json; Scalar interactive API reference at /scalar.
app.MapOpenApi().AllowAnonymous();
app.MapScalarApiReference().AllowAnonymous();

app.MapTenantEndpoints();
app.MapPlanEndpoints();
app.MapApiKeyEndpoints();
app.MapResolutionEndpoints();
app.MapInternalPingEndpoints();
app.MapInternalTenantEndpoints();
app.MapInternalPlanEndpoints();

app.Run();
