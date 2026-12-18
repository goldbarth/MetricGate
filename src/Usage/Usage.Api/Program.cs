using System.Reflection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Usage.Api.Auth;
using Usage.Api.Endpoints;
using Usage.Api.Exceptions;
using Usage.Api.Health;
using Usage.Api.Observability;
using Usage.Application;
using Usage.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

var keycloak = builder.Configuration.GetSection("Keycloak");
var internalTokenValidation = InternalJwtValidation.CreateParameters(builder.Configuration);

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
        // Validates the HS256 token minted by the Rails frontend (issuer "web", #243, ADR-009/ADR-014).
        // Symmetric key from Internal:Keys:web, no metadata/authority. Raw JWT claim names are
        // kept so "sub" identifies which service called.
        options.MapInboundClaims = false;
        options.TokenValidationParameters = internalTokenValidation;
    });

builder.Services.AddAuthorization(options =>
{
    // Internal service-to-service calls authenticate on the dedicated
    // Internal scheme only — never via a Keycloak user token.
    options.AddPolicy(Policies.Internal, policy =>
    {
        policy.AddAuthenticationSchemes(AuthSchemes.Internal);
        policy.RequireAuthenticatedUser();
    });
});
builder.Services.AddTransient<IClaimsTransformation, KeycloakRolesClaimsTransformation>();
builder.Services.AddScoped<IAuthorizationHandler, TenantSubtreeAuthorizationHandler>();

builder.Services
    .AddApplication(builder.Configuration)
    .AddInfrastructure(builder.Configuration);

builder.Services.AddObservability(builder.Configuration);

// ApiDescription.Server hosts the API in GetDocument.Insider to discover its routes.
if (Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider")
{
    builder.Services.RemoveAll<IHostedService>();
}

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database")
    .AddTypeActivatedCheck<KafkaConsumerHealthCheck>("kafka-consumer", TimeSpan.FromSeconds(30));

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

app.MapReportEndpoints();

app.Run();

public partial class Program;
