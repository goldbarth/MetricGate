using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Duende.AccessTokenManagement.OpenIdConnect;
using Microsoft.AspNetCore.Authentication;
using Duende.Bff;
using Bff.Auth;
using Bff.Enforcement;
using Bff.Health;
using Bff.Plans;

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

        // CSRF / antiforgery protection (#167). Duende's BFF anti-forgery middleware is
        // registered automatically and rejects any state-changing request to a BFF API
        // endpoint that lacks the static header below. The defence is the custom-header
        // requirement combined with the SameSite=Strict session cookie: a cross-site
        // attacker can neither set a custom header (it triggers a CORS preflight the BFF
        // never approves) nor have the browser attach the session cookie. The values are
        // Duende's defaults; set explicitly so the antiforgery contract is visible in the
        // security pipeline and stays stable for the Angular client and the Plans proxy.
        // The check applies only to endpoints carrying BFF API metadata, so GET/read and
        // management endpoints (/bff/login, /bff/user) are unaffected. The check is enabled
        // by default (DisableAntiForgeryCheck is off) and is deliberately left at that default.
        options.AntiForgeryHeaderName = "X-CSRF";
        options.AntiForgeryHeaderValue = "1";
    })
    .AddServerSideSessions();

// ── Silent token refresh (#166) ──────────────────────────────────────────────
// Duende's user-token management (bundled with the BFF) refreshes the access token
// on demand from the server-side refresh token, transparent to the browser: the
// renewed token never touches the browser, and the refresh token stays in the
// server-side session (ADR-010). The threshold is made explicit here — refresh once
// the access token is within a minute of expiry (Duende's default) — so a token is
// renewed just-in-time before it is used to forward a request to a backend service
// (#168). A refresh that fails (e.g. the refresh token is revoked or the SSO session
// ended) surfaces as a 401 to the frontend, which then re-initiates login.
builder.Services.Configure<UserTokenManagementOptions>(options =>
{
    options.RefreshBeforeExpiration = TimeSpan.FromMinutes(1);
});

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

// Project Keycloak realm roles onto role claims so the admin authorization layer can gate on them
// (ADR-012, #176a) — mirrors the Plans transformation so both tiers read the same source.
builder.Services.AddTransient<IClaimsTransformation, KeycloakRolesClaimsTransformation>();

// ── BFF → Plans edge (#168) ───────────────────────────────────────────────────
// Service-to-service authentication only: the named "Plans" client attaches a freshly
// minted Internal JWT (issuer "bff", audience "plans") to every outbound request via the
// DelegatingHandler. Plans validates it under its Internal scheme (ADR-009/ADR-010). This
// wiring carries no executing forward of user operations — the first such endpoint, with
// the BFF authorization layer in front of it, is M8 work.
builder.Services.Configure<PlansClientOptions>(
    builder.Configuration.GetSection(PlansClientOptions.SectionName));
builder.Services.AddSingleton<InternalJwtGenerator>();
builder.Services.AddTransient<InternalJwtHandler>();
builder.Services
    .AddHttpClient(PlansClientOptions.HttpClientName, client =>
        client.BaseAddress = new Uri(builder.Configuration[$"{PlansClientOptions.SectionName}:BaseUrl"]
            ?? throw new InvalidOperationException("PlansClient:BaseUrl is not configured.")))
    .AddHttpMessageHandler<InternalJwtHandler>();

// ── BFF → Enforcement edge (#184) ─────────────────────────────────────────────
// The demo check widget's edge. Unlike the Plans client this carries no internal JWT: the
// Enforcement check API authenticates by API key, so the named "Enforcement" client is a plain
// HttpClient and the demo key is attached per request in the endpoint (server-side only, never in
// the browser). BaseUrl/DemoApiKey are empty outside Development, where the widget reports the demo
// as unavailable instead of forwarding.
builder.Services.Configure<EnforcementClientOptions>(
    builder.Configuration.GetSection(EnforcementClientOptions.SectionName));
builder.Services
    .AddHttpClient(EnforcementClientOptions.HttpClientName, client =>
        client.BaseAddress = new Uri(builder.Configuration[$"{EnforcementClientOptions.SectionName}:BaseUrl"]
            ?? throw new InvalidOperationException("EnforcementClient:BaseUrl is not configured.")));

// Subtree data acquisition + admin authorization (#174/#176a, ADR-012). SubtreeResolver fetches
// hierarchy from Plans; AdminAuthorizationService applies the role gate and the shared containment
// rule before any mutating admin action is forwarded.
builder.Services.AddScoped<SubtreeResolver>();
builder.Services.AddScoped<AdminAuthorizationService>();

var app = builder.Build();

// Serve the Angular bundle from the same origin as the API (#169). Static assets are served
// before authentication so the SPA shell and its assets load anonymously — the app then calls
// /bff/user, gets 401 when no session exists, and starts the login flow. Requiring auth here
// would redirect to OIDC before the SPA could ever load.
app.UseStaticFiles();

app.UseAuthentication();
app.UseBff();
app.UseAuthorization();

// Duende.BFF v4 auto-maps the management endpoints (/bff/login, /bff/logout,
// /bff/user, …) via AutomaticallyRegisterBffMiddleware; an explicit
// MapBffManagementEndpoints() call would be ignored.

app.MapPlansEdgeEndpoints();
app.MapSubtreeEndpoints();
app.MapTenantEndpoints();
app.MapPlanEndpoints();
app.MapEffectivePlanEndpoints();
app.MapCheckEndpoints();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
});

// SPA fallback (#169): any unmatched GET that is not a static file resolves to index.html, so
// client-side deep links (e.g. /tenants/123) survive a browser refresh instead of 404-ing.
// As a fallback it runs last and only when no other endpoint matched, so the API surface
// (/bff/*, /signin-oidc, /diagnostics/*, /health) is untouched — API and static share one origin.
app.MapFallbackToFile("index.html");

app.Run();

// Exposed so the integration test host (Tests.Bff.Integration) can boot the real BFF pipeline via
// WebApplicationFactory<Program>. Top-level statements otherwise compile to an internal Program.
public partial class Program;
