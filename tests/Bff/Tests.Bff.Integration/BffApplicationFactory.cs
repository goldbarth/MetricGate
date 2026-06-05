using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Tests.Bff.Integration;

/// <summary>
/// A tenant node shape matching what Plans' internal subtree endpoint returns (adjacency via ParentId).
/// </summary>
internal sealed record TenantNode(Guid Id, string Name, string Type, Guid? ParentId, DateTimeOffset CreatedAt);

/// <summary>
/// The fixed hierarchy the integration tests reason about: a reseller caller with one in-subtree child,
/// and one foreign tenant outside the caller's subtree.
/// </summary>
internal static class Hierarchy
{
    public static readonly Guid Caller = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid InSubtree = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid Foreign = Guid.Parse("33333333-3333-3333-3333-333333333333");

    // The caller's subtree as Plans would return it: caller + one descendant. Foreign is absent, so the
    // shared containment rule reports it outside the subtree.
    public static readonly TenantNode[] CallerSubtree =
    [
        new(Caller, "Caller", "Reseller", null, DateTimeOffset.UnixEpoch),
        new(InSubtree, "Child", "Customer", Caller, DateTimeOffset.UnixEpoch),
    ];
}

/// <summary>
/// Boots the real BFF pipeline (auth, Duende.BFF anti-forgery, the move endpoint, the
/// AdminAuthorizationService) in-memory, with two seams replaced:
/// <list type="bullet">
/// <item>Authentication: a <see cref="TestAuthHandler"/> signs every request in as the fixed reseller
/// caller (role <c>reseller-admin</c>, <c>tenant_id</c> = <see cref="Hierarchy.Caller"/>), so tests
/// exercise authorization without standing up Keycloak/OIDC.</item>
/// <item>The Plans edge: the named <c>Plans</c> HttpClient's network handler is stubbed
/// (<see cref="StubPlansHandler"/>) to serve the caller's subtree and accept the forwarded move, so no
/// real Plans service is needed. The InternalJwtHandler stays in the pipeline — the stub just ignores
/// the bearer token.</item>
/// </list>
/// </summary>
internal sealed class BffApplicationFactory : WebApplicationFactory<Program>
{
    /// <summary>Records the requests that reached the stubbed Plans edge, so tests can assert a move was (or was not) forwarded.</summary>
    public StubPlansHandler PlansHandler { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Dummy OIDC config so the host builds; the OIDC scheme is never exercised — the Test
                // scheme is the default authenticate scheme below.
                ["Oidc:Authority"] = "https://localhost/realms/test",
                ["Oidc:ClientId"] = "test",
                ["Oidc:ClientSecret"] = "test",
                ["Oidc:RequireHttpsMetadata"] = "false",
                // A 32+ byte secret so the InternalJwtHandler can mint an HS256 token for the (stubbed) Plans calls.
                ["PlansClient:BaseUrl"] = "http://plans.test",
                ["PlansClient:InternalJwtSecret"] = "integration-test-internal-secret-0123456789",
            });
        });

        builder.ConfigureTestServices(services =>
        {
            // Make the Test scheme the default so `.RequireAuthorization()` authenticates the fixed caller.
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                options.DefaultScheme = TestAuthHandler.SchemeName;
            });

            // Replace the network end of the named Plans client with the in-memory stub. The
            // InternalJwtHandler delegating handler from Program.cs stays in front of it.
            services.AddHttpClient(global::Bff.Plans.PlansClientOptions.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => PlansHandler);
        });
    }
}

/// <summary>Signs every request in as the fixed reseller caller (role + tenant_id claim).</summary>
internal sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.Role, "reseller-admin"),
            new Claim("tenant_id", Hierarchy.Caller.ToString()),
        };
        var identity = new ClaimsIdentity(claims, SchemeName);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}

/// <summary>
/// In-memory stand-in for the Plans internal API over the BFF's Plans edge. Serves the caller's subtree
/// for containment resolution and accepts a forwarded move (204). Records every request so tests can
/// assert whether a move was forwarded.
/// </summary>
internal sealed class StubPlansHandler : HttpMessageHandler
{
    public List<(HttpMethod Method, string Path)> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        Requests.Add((request.Method, path));

        // Subtree lookup for the AdminAuthorizationService containment check.
        if (request.Method == HttpMethod.Get && path.EndsWith("/subtree", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(Hierarchy.CallerSubtree),
            });
        }

        // The forwarded move on the happy path — Plans answers 204 No Content.
        if (request.Method == HttpMethod.Patch && path.EndsWith("/parent", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    /// <summary>True if a move was forwarded to Plans (a PATCH to an internal /parent endpoint).</summary>
    public bool ForwardedMove =>
        Requests.Exists(r => r.Method == HttpMethod.Patch && r.Path.EndsWith("/parent", StringComparison.Ordinal));
}
