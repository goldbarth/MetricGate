using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace Tests.Bff.Integration;

/// <summary>
/// Auth-hardening parity for the BFF (#186): the CSRF rejection path and subtree-isolation 403s on the
/// read side, complementing the happy-path OIDC flow (AuthFlowTests) and the write-side authorization
/// suites (the *AuthorizationTests). Driven through the full BFF pipeline with the Plans edge stubbed;
/// authentication uses the Test scheme so the focus stays on anti-forgery and subtree containment.
/// </summary>
public sealed class BffAuthHardeningTests
{
    private const string CsrfHeaderName = "X-CSRF";
    private const string CsrfHeaderValue = "1";

    private static HttpClient CreateClient(BffApplicationFactory factory, bool withCsrf = true)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (withCsrf)
        {
            client.DefaultRequestHeaders.Add(CsrfHeaderName, CsrfHeaderValue);
        }
        return client;
    }

    // ── CSRF rejection ───────────────────────────────────────────────────────────

    [Fact]
    public async Task MutatingRequest_WithoutAntiForgeryHeader_IsRejected_AndDoesNotForward()
    {
        using var factory = new BffApplicationFactory();
        factory.User.Roles = ["root-admin"]; // authorized by role — so only the anti-forgery gate can reject
        using var client = CreateClient(factory, withCsrf: false);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/plans")
        {
            Content = JsonContent.Create(new
            {
                ownerTenantId = Hierarchy.Caller,
                name = "Gold",
                monthlyQuota = 1000,
                rateLimitCapacity = 10,
                refillRatePerSecond = 1m,
            }),
        };

        var response = await client.SendAsync(request);

        // Duende's anti-forgery middleware rejects the mutating call before it reaches the endpoint.
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        factory.PlansHandler.ForwardedPlanWrite.ShouldBeFalse();
    }

    [Fact]
    public async Task MutatingRequest_WithAntiForgeryHeader_IsAccepted()
    {
        using var factory = new BffApplicationFactory();
        factory.User.Roles = ["root-admin"];
        using var client = CreateClient(factory); // carries X-CSRF

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/plans")
        {
            Content = JsonContent.Create(new
            {
                ownerTenantId = Hierarchy.Caller,
                name = "Gold",
                monthlyQuota = 1000,
                rateLimitCapacity = 10,
                refillRatePerSecond = 1m,
            }),
        };

        var response = await client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        factory.PlansHandler.ForwardedPlanWrite.ShouldBeTrue();
    }

    // ── Subtree isolation on the read path (parity with V1 Plans #15) ────────────

    [Fact]
    public async Task ReadingPlansForAForeignTenant_Returns403_AndDoesNotForward()
    {
        using var factory = new BffApplicationFactory(); // default: reseller-admin over the caller subtree
        using var client = CreateClient(factory);

        // The owner tenant lies outside the caller's subtree — the read is refused at the BFF before any
        // Plans call, exactly like the write-side move/assign checks (ADR-012).
        var response = await client.GetAsync($"/api/plans?ownerId={Hierarchy.Foreign}");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        factory.PlansHandler.ForwardedPlanWrite.ShouldBeFalse();
    }

    [Fact]
    public async Task ReadingPlansWithoutAnOwner_Returns400()
    {
        using var factory = new BffApplicationFactory();
        using var client = CreateClient(factory);

        // The plans read is always scoped to a selected owner; a missing owner is a client error, not an
        // implicit all-tenants read.
        var response = await client.GetAsync("/api/plans");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
