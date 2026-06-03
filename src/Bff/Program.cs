using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Duende.Bff;
using Bff.Health;

var builder = WebApplication.CreateBuilder(args);

// ── Duende.BFF ──────────────────────────────────────────────────────────────
// BFF services + the cookie session scheme. The OIDC challenge scheme that drives
// the Keycloak authorization-code flow is wired in #164; until then the management
// login/logout endpoints are mapped but have no upstream provider to challenge.
builder.Services.AddBff();

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie(options =>
    {
        // Browser holds only this httpOnly, Secure, SameSite session cookie — never
        // token material (ADR-010). The token-bearing OIDC handler is added in #164.
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
    });

builder.Services.AddAuthorization();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseAuthentication();
app.UseBff();
app.UseAuthorization();

// Duende.BFF v4 auto-maps the management endpoints (/bff/login, /bff/logout,
// /bff/user, …) via AutomaticallyRegisterBffMiddleware; an explicit
// MapBffManagementEndpoints() call would be ignored.

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
});

app.Run();
