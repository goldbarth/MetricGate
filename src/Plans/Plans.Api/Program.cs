using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Plans.Api.Auth;
using Plans.Api.Endpoints;
using Plans.Api.Exceptions;
using Plans.Api.Health;
using Plans.Api.Observability;
using Plans.Application;
using Plans.Infrastructure;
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
        // Validates the shared HS256 token minted by Enforcement's InternalJwtGenerator
        // (issuer "enforcement", audience "plans"). Symmetric key, no metadata/authority.
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "enforcement",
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

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database");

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
app.MapOpenApi().AllowAnonymous();
app.MapScalarApiReference().AllowAnonymous();

app.MapTenantEndpoints();
app.MapPlanEndpoints();
app.MapApiKeyEndpoints();
app.MapResolutionEndpoints();

app.Run();
