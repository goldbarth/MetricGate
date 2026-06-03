using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Duende.Bff;
using Bff.Health;

var builder = WebApplication.CreateBuilder(args);

var oidc = builder.Configuration.GetSection("Oidc");

// ── Duende.BFF ──────────────────────────────────────────────────────────────
// Server-side sessions keep the OIDC tokens in a server-side store; the browser
// cookie carries only a session key, never token material (ADR-010, src/Bff/CLAUDE.md).
// In-memory store for development — a persistent store (EF/Redis) is required in
// production so sessions survive restarts and span instances.
builder.Services
    .AddBff(options =>
    {
        // On logout, revoke the refresh token at Keycloak so the session's long-lived
        // credential cannot be reused after sign-out — server-side invalidation extends
        // to the IdP, not just the local session store. Duende's default is already true;
        // set explicitly to make the logout guarantee visible in the security pipeline (#165).
        options.RevokeRefreshTokenOnLogout = true;
    })
    .AddServerSideSessions();

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
        options.DefaultSignOutScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie(options =>
    {
        // Browser holds only this httpOnly, Secure, SameSite session cookie — never
        // token material (ADR-010).
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
    })
    .AddOpenIdConnect(options =>
    {
        // Server-side authorization-code-with-PKCE flow against Keycloak. The BFF is a
        // confidential client; the code is exchanged for tokens on the back channel and
        // the tokens are saved into the server-side session — they never reach the browser.
        options.Authority = oidc["Authority"];
        options.ClientId = oidc["ClientId"];
        options.ClientSecret = oidc["ClientSecret"];
        options.RequireHttpsMetadata = oidc.GetValue<bool>("RequireHttpsMetadata");

        options.ResponseType = OpenIdConnectResponseType.Code;
        options.ResponseMode = OpenIdConnectResponseMode.Query;
        options.UsePkce = true;

        // Pushed Authorization Requests: the authorization parameters are sent on the
        // back channel and only a request_uri travels through the browser. Keycloak
        // advertises PAR, so this is active. Note: Keycloak rejects wildcard redirect
        // URIs under PAR — the client's redirect URIs in the realm seed must be exact.
        options.PushedAuthorizationBehavior = PushedAuthorizationBehavior.UseIfAvailable;

        // Persist the exchanged tokens into the (server-side) session for forwarding to
        // backend services (#168) and silent refresh (#166).
        options.SaveTokens = true;
        options.GetClaimsFromUserInfoEndpoint = true;
        options.MapInboundClaims = false;

        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Scope.Add("email");

        options.TokenValidationParameters.NameClaimType = "preferred_username";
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
