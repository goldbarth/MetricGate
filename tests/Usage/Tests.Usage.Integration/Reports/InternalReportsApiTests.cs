using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Tests.Usage.Integration.Infrastructure;
using Usage.Application.Reports;
using Usage.Contracts.Reports;
using Usage.Domain.Aggregation;
using Usage.Domain.Hierarchy;

namespace Tests.Usage.Integration.Reports;

/// <summary>
/// <c>GET /internal/reports/usage/{tenantId}</c> (#243): authenticated only by an Internal JWT from
/// issuer "web" and serving the same report semantics as the user-facing <c>/api/</c> endpoint.
/// </summary>
public sealed class InternalReportsApiTests(UsageWebApplicationFactory factory)
    : IClassFixture<UsageWebApplicationFactory>
{
    private static readonly DateTimeOffset P1 = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset P2 = new(2026, 6, 1, 11, 0, 0, TimeSpan.Zero);
    private static readonly string[] KeycloakRoles = ["root-admin"];

    // ── Same semantics as /api/ ──

    [Theory]
    [InlineData("granularity=Hourly")]
    [InlineData("granularity=hourly&from=2026-06-01T10:30:00Z")]
    [InlineData("granularity=Hourly&pageSize=1")]
    [InlineData("")]
    public async Task WebTokenReturnsSameBodyAsApiEndpoint(string query)
    {
        var tree = await SeedAsync();

        var apiResponse = await GetApiAsRootAdmin($"/api/reports/usage/{tree.Reseller}?{query}");
        var internalResponse = await GetWithToken(
            $"/internal/reports/usage/{tree.Reseller}?{query}", WebToken());

        apiResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        internalResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await internalResponse.Content.ReadAsStringAsync())
            .ShouldBe(await apiResponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task WebTokenReturnsSubtreeReport()
    {
        var tree = await SeedAsync();

        var response = await GetWithToken(
            $"/internal/reports/usage/{tree.Reseller}?granularity=Hourly", WebToken());

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var report = await response.Content.ReadFromJsonAsync<UsageReportResponse>();
        report.ShouldNotBeNull();
        report.Items.Select(i => i.Period).ShouldBe([P1, P2]);
        report.Items[0].TotalCalls.ShouldBe(15); // reseller 10 + customer 5, sibling tree excluded
        report.NextCursor.ShouldBeNull();
    }

    [Fact]
    public async Task UnknownGranularityReturnsBadRequestProblemDetails()
    {
        var tree = await SeedAsync();

        var response = await GetWithToken(
            $"/internal/reports/usage/{tree.Reseller}?granularity=Weekly", WebToken());

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Status.ShouldBe(400);
        problem.Title.ShouldBe("Invalid granularity");
    }

    [Theory]
    [InlineData("0", 100)]
    [InlineData("5000", 1000)]
    [InlineData("-3", 100)]
    [InlineData("250", 250)]
    [InlineData(null, 100)]
    public async Task PageSizeIsNormalized(string? pageSize, int expected)
    {
        var recorder = new PageSizeRecorder();
        await using var recordingFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => recorder.Decorate(services)));
        var tenantId = Guid.NewGuid();
        var query = pageSize is null ? "" : $"?pageSize={pageSize}";

        using var client = recordingFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", WebToken());
        var response = await client.GetAsync($"/internal/reports/usage/{tenantId}{query}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        recorder.PageSizes[tenantId].ShouldBe(expected);
    }

    [Fact]
    public async Task ServiceCallerReadsTenantOutsideAnyUserSubtree()
    {
        var tree = await SeedAsync();

        var response = await GetWithToken(
            $"/internal/reports/usage/{tree.OtherRoot}?granularity=Hourly", WebToken());

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ── Authentication ──

    [Fact]
    public async Task MissingTokenIsUnauthorized()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/internal/reports/usage/{Guid.NewGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task KeycloakUserTokenIsUnauthorized()
    {
        using var rsa = RSA.Create(2048);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "http://localhost:9999/realms/test",
            Audience = "metricgate-usage",
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, "user-1")]),
            Claims = new Dictionary<string, object>
            {
                ["realm_access"] = new Dictionary<string, object> { ["roles"] = KeycloakRoles },
            },
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(new RsaSecurityKey(rsa), SecurityAlgorithms.RsaSha256),
        });

        var response = await GetWithToken($"/internal/reports/usage/{Guid.NewGuid()}", token);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AuthenticatedUserOnUserSchemeIsUnauthorized()
    {
        // The test scheme stands in for an authenticated Keycloak user on the default scheme;
        // the Internal policy evaluates only the Internal scheme.
        var response = await GetApiAsRootAdmin($"/internal/reports/usage/{Guid.NewGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenSignedWithWrongKeyIsUnauthorized()
    {
        var token = WebToken(key: "not-the-web-key-0123456789-abcdef-0123");

        var response = await GetWithToken($"/internal/reports/usage/{Guid.NewGuid()}", token);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenForPlansAudienceIsUnauthorized()
    {
        var response = await GetWithToken(
            $"/internal/reports/usage/{Guid.NewGuid()}", WebToken(audience: "plans"));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("bff")]
    [InlineData("enforcement")]
    public async Task OtherIssuerSignedWithWebKeyIsUnauthorized(string issuer)
    {
        var response = await GetWithToken(
            $"/internal/reports/usage/{Guid.NewGuid()}", WebToken(issuer: issuer));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ExpiredTokenIsUnauthorized()
    {
        var token = WebToken(expires: DateTime.UtcNow.AddMinutes(-2));

        var response = await GetWithToken($"/internal/reports/usage/{Guid.NewGuid()}", token);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task WebTokenOnApiEndpointIsUnauthorized()
    {
        var tree = await SeedAsync();

        var response = await GetWithToken(
            $"/api/reports/usage/{tree.Reseller}?granularity=Hourly", WebToken());

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ── Helpers ──

    private async Task<HttpResponseMessage> GetWithToken(string url, string token)
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.GetAsync(url);
    }

    private async Task<HttpResponseMessage> GetApiAsRootAdmin(string url)
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "root-admin");
        return await client.GetAsync(url);
    }

    private static string WebToken(
        string issuer = "web",
        string audience = "usage",
        string key = UsageWebApplicationFactory.WebInternalKey,
        DateTime? expires = null)
    {
        var expiry = expires ?? DateTime.UtcNow.AddMinutes(5);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, $"{issuer}-service")]),
            NotBefore = expiry.AddMinutes(-10),
            IssuedAt = expiry.AddMinutes(-10),
            Expires = expiry,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256),
        });
    }

    private async Task<Tree> SeedAsync()
    {
        var tree = new Tree(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        await using var db = factory.CreateDbContext();
        db.TenantHierarchy.AddRange(
            new TenantHierarchyReadModel(tree.Root, null, "Root", "Root", now),
            new TenantHierarchyReadModel(tree.Reseller, tree.Root, "Reseller", "Reseller", now),
            new TenantHierarchyReadModel(tree.Customer, tree.Reseller, "Customer", "C1", now),
            new TenantHierarchyReadModel(tree.OtherRoot, null, "Root", "Other", now));
        db.UsageAggregates.AddRange(
            Aggregate(tree.Reseller, P1, 10, 8, 2),
            Aggregate(tree.Customer, P1, 5, 5, 0),
            Aggregate(tree.Customer, P2, 7, 6, 1),
            Aggregate(tree.OtherRoot, P1, 100, 100, 0));
        await db.SaveChangesAsync();

        return tree;
    }

    private static UsageAggregate Aggregate(Guid tenantId, DateTimeOffset period, long total, long allowed, long denied) =>
        new(Guid.NewGuid(), tenantId, AggregationGranularity.Hourly, period, total, allowed, denied, DateTimeOffset.UtcNow);

    private sealed record Tree(Guid Root, Guid Reseller, Guid Customer, Guid OtherRoot);

    /// <summary>Wraps the registered report query and records the page size each call received.</summary>
    private sealed class PageSizeRecorder
    {
        public ConcurrentDictionary<Guid, int> PageSizes { get; } = new();

        public void Decorate(IServiceCollection services)
        {
            var original = services.Single(d => d.ServiceType == typeof(IUsageReportQuery));
            services.Remove(original);
            services.AddScoped<IUsageReportQuery>(sp => new RecordingQuery(
                (IUsageReportQuery)ActivatorUtilities.CreateInstance(sp, original.ImplementationType!), this));
        }

        private sealed class RecordingQuery(IUsageReportQuery inner, PageSizeRecorder recorder) : IUsageReportQuery
        {
            public Task<UsageReportResponse> GetSubtreeReportAsync(
                Guid rootTenantId,
                AggregationGranularity granularity,
                DateTimeOffset? from,
                DateTimeOffset? to,
                DateTimeOffset? cursor,
                int pageSize,
                CancellationToken ct = default)
            {
                recorder.PageSizes[rootTenantId] = pageSize;
                return inner.GetSubtreeReportAsync(rootTenantId, granularity, from, to, cursor, pageSize, ct);
            }
        }
    }
}
