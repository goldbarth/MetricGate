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
/// The identity the <see cref="TestAuthHandler"/> signs each request in as. Defaults to the reseller
/// caller; a test can flip the role (e.g. to <c>root-admin</c>) before issuing a request to drive a
/// different authorization outcome. Resolved as a singleton so the handler and the test share one instance.
/// </summary>
internal sealed class TestUser
{
    public List<string> Roles { get; set; } = ["reseller-admin"];
    public Guid TenantId { get; set; } = Hierarchy.Caller;
}

/// <summary>
/// Boots the real BFF pipeline (auth, Duende.BFF anti-forgery, the forwarding endpoints, the
/// AdminAuthorizationService) in-memory, with two seams replaced:
/// <list type="bullet">
/// <item>Authentication: a <see cref="TestAuthHandler"/> signs every request in as the configured
/// <see cref="User"/> (default: role <c>reseller-admin</c>, <c>tenant_id</c> = <see cref="Hierarchy.Caller"/>),
/// so tests exercise authorization without standing up Keycloak/OIDC.</item>
/// <item>The Plans edge: the named <c>Plans</c> HttpClient's network handler is stubbed
/// (<see cref="StubPlansHandler"/>) to serve the caller's subtree and accept the forwarded write, so no
/// real Plans service is needed. The InternalJwtHandler stays in the pipeline — the stub just ignores
/// the bearer token.</item>
/// </list>
/// </summary>
internal sealed class BffApplicationFactory : WebApplicationFactory<Program>
{
    /// <summary>Records the requests that reached the stubbed Plans edge, so tests can assert a write was (or was not) forwarded.</summary>
    public StubPlansHandler PlansHandler { get; } = new();

    /// <summary>The stubbed Enforcement check edge (#184), so tests can assert the demo check was forwarded with the demo key.</summary>
    public StubEnforcementHandler EnforcementHandler { get; } = new();

    /// <summary>The identity each request is signed in as; mutate before issuing a request to change role/tenant.</summary>
    public TestUser User { get; } = new();

    /// <summary>The demo key the check edge attaches (#184); set empty before CreateClient to model an environment without a seeded demo key.</summary>
    public string DemoApiKey { get; init; } = "demo-metricgate-key";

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
                // The demo check edge (#184): a base URL so the named client builds, and the seeded
                // demo key the endpoint attaches as X-Api-Key. The network end is stubbed below.
                ["EnforcementClient:BaseUrl"] = "http://enforcement.test",
                ["EnforcementClient:DemoApiKey"] = DemoApiKey,
            });
        });

        builder.ConfigureTestServices(services =>
        {
            // Share the configured identity with the auth handler.
            services.AddSingleton(User);

            // Make the Test scheme the default so `.RequireAuthorization()` authenticates the caller.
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

            // Replace the network end of the named Enforcement client with the in-memory stub (#184).
            services.AddHttpClient(global::Bff.Enforcement.EnforcementClientOptions.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => EnforcementHandler);
        });
    }
}

/// <summary>Signs every request in as the configured <see cref="TestUser"/> (role + tenant_id claims).</summary>
internal sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    TestUser user)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var claims = user.Roles.Select(role => new Claim(ClaimTypes.Role, role)).ToList();
        claims.Add(new Claim("tenant_id", user.TenantId.ToString()));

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

        // Forwarded plan-definition create — Plans answers 201 Created with the new plan.
        if (request.Method == HttpMethod.Post && path.Equals("/internal/plans", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(SamplePlan) });
        }

        // Forwarded plan-definition edit — Plans answers 200 OK with the updated plan.
        if (request.Method == HttpMethod.Patch && path.StartsWith("/internal/plans/", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(SamplePlan) });
        }

        // Forwarded plan assignment — Plans answers 200 OK with the assignment (warning omitted here).
        if (request.Method == HttpMethod.Post &&
            path.StartsWith("/internal/tenants/", StringComparison.Ordinal) &&
            path.EndsWith("/plan", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(SampleAssignment) });
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private static readonly object SamplePlan = new
    {
        id = Guid.Parse("44444444-4444-4444-4444-444444444444"),
        ownerTenantId = Hierarchy.Caller,
        name = "Sample",
        monthlyQuota = 1000,
        rateLimitCapacity = 10,
        refillRatePerSecond = 1m,
    };

    private static readonly object SampleAssignment = new
    {
        assignmentId = Guid.Parse("55555555-5555-5555-5555-555555555555"),
        tenantId = Hierarchy.InSubtree,
        planId = Guid.Parse("44444444-4444-4444-4444-444444444444"),
        validFrom = DateTimeOffset.UnixEpoch,
        warning = (string?)null,
    };

    /// <summary>True if a move was forwarded to Plans (a PATCH to an internal /parent endpoint).</summary>
    public bool ForwardedMove =>
        Requests.Exists(r => r.Method == HttpMethod.Patch && r.Path.EndsWith("/parent", StringComparison.Ordinal));

    /// <summary>True if a plan-definition create or edit was forwarded to Plans (a POST/PATCH to /internal/plans).</summary>
    public bool ForwardedPlanWrite =>
        Requests.Exists(r =>
            (r.Method == HttpMethod.Post || r.Method == HttpMethod.Patch) &&
            r.Path.StartsWith("/internal/plans", StringComparison.Ordinal));

    /// <summary>True if a plan assignment was forwarded to Plans (a POST to an internal /tenants/{id}/plan endpoint).</summary>
    public bool ForwardedAssignment =>
        Requests.Exists(r =>
            r.Method == HttpMethod.Post &&
            r.Path.StartsWith("/internal/tenants/", StringComparison.Ordinal) &&
            r.Path.EndsWith("/plan", StringComparison.Ordinal));
}

/// <summary>
/// In-memory stand-in for the Enforcement check API over the BFF's demo check edge (#184). Answers a
/// fixed allow decision with counter state and records the X-Api-Key it was called with, so tests can
/// assert the BFF attached the server-held demo key and relayed the decision verbatim.
/// </summary>
internal sealed class StubEnforcementHandler : HttpMessageHandler
{
    /// <summary>The API key the last forwarded check carried in its X-Api-Key header, if any.</summary>
    public string? LastApiKey { get; private set; }

    /// <summary>Number of checks forwarded to the (stubbed) Enforcement service.</summary>
    public int CheckCount { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;

        if (request.Method == HttpMethod.Post && path.Equals("/check", StringComparison.Ordinal))
        {
            CheckCount++;
            LastApiKey = request.Headers.TryGetValues("X-Api-Key", out var values)
                ? values.FirstOrDefault()
                : null;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    decision = "allow",
                    reason = (string?)null,
                    tenantId = Hierarchy.InSubtree,
                    plan = new { name = "Demo Plan", monthlyQuota = 1000, rateLimitCapacity = 10, refillRatePerSecond = 1.0 },
                    counters = new { rateLimitTokensRemaining = 9.0, quotaRemaining = 999 },
                }),
            });
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
