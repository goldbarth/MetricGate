using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Tests.Bff.Integration.AuthFlow;

/// <summary>
/// Boots the real BFF auth pipeline — the cookie session, the OpenID Connect handler, and Duende.BFF's
/// management endpoints (<c>/bff/login</c>, <c>/bff/user</c>, <c>/bff/logout</c>) — with the identity
/// provider replaced by the in-process <see cref="FakeIdentityProvider"/>. Unlike the authorization
/// tests' factory, authentication is NOT stubbed: this exercises the genuine login → callback → session
/// → logout flow (#186), just against a deterministic IdP rather than a live Keycloak.
///
/// The Plans and Enforcement edges are stubbed so the host builds and forwards resolve without a real
/// backend. Tests must talk to the host over <c>https</c> (see <see cref="CreateBrowser"/>): the session
/// cookie is marked <c>Secure</c>, so it is only set and returned over an https request.
/// </summary>
internal sealed class AuthFlowApplicationFactory : WebApplicationFactory<Program>
{
    private const string ClientId = "metricgate-admin";

    public FakeIdentityProvider IdentityProvider { get; } = new(ClientId);

    public StubPlansHandler PlansHandler { get; } = new();
    public StubEnforcementHandler EnforcementHandler { get; } = new();

    /// <summary>
    /// A client that talks to the host over https (so the Secure session cookie round-trips) and does
    /// not auto-follow redirects. It carries the static anti-forgery header the Angular client sends on
    /// every call (#167), which Duende's <c>/bff/*</c> management endpoints require.
    /// </summary>
    public HttpClient CreateBrowser()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true,
        });
        client.DefaultRequestHeaders.Add("X-CSRF", "1");
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Oidc:Authority"] = FakeIdentityProvider.Authority,
                ["Oidc:ClientId"] = ClientId,
                ["Oidc:ClientSecret"] = "test-secret",
                ["Oidc:RequireHttpsMetadata"] = "false",
                ["PlansClient:BaseUrl"] = "http://plans.test",
                ["PlansClient:InternalJwtSecret"] = "integration-test-internal-secret-0123456789",
                ["EnforcementClient:BaseUrl"] = "http://enforcement.test",
                ["EnforcementClient:DemoApiKey"] = "demo-metricgate-key",
            });
        });

        builder.ConfigureTestServices(services =>
        {
            // Point the OIDC handler at the in-process IdP: a static configuration (no discovery/JWKS
            // network call) plus a back-channel that answers the token and userinfo calls. Configured
            // as a named-options Configure delegate so it composes with Program.cs's AddOpenIdConnect.
            services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, options =>
            {
                options.Configuration = IdentityProvider.BuildConfiguration();
                options.Backchannel = IdentityProvider.CreateBackchannel();
            });

            // Stub the backend edges so the host builds and any forward resolves without a real service.
            services.AddHttpClient(global::Bff.Plans.PlansClientOptions.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => PlansHandler);
            services.AddHttpClient(global::Bff.Enforcement.EnforcementClientOptions.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => EnforcementHandler);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            IdentityProvider.Dispose();
        }
    }
}
