using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace Tests.Bff.Integration;

/// <summary>
/// End-to-end authorization tests for the plan-definition create/edit endpoints (#178), driving real
/// HTTP through the full BFF pipeline. Plan-catalog authoring is root-admin only (V1 parity): the BFF
/// gates the caller's role and rejects a non-root caller with 403 BEFORE any Plans call (ADR-012). A
/// root-admin caller is forwarded to Plans. The Plans edge is stubbed; only the BFF's own enforcement
/// is under test.
/// </summary>
public sealed class PlanDefinitionAuthorizationTests
{
    private const string CsrfHeaderName = "X-CSRF";
    private const string CsrfHeaderValue = "1";

    private static readonly Guid PlanId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private static HttpClient CreateClient(BffApplicationFactory factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(CsrfHeaderName, CsrfHeaderValue);
        return client;
    }

    private static HttpRequestMessage CreatePlan() =>
        new(HttpMethod.Post, "/api/plans")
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

    private static HttpRequestMessage EditPlan() =>
        new(HttpMethod.Patch, $"/api/plans/{PlanId}")
        {
            Content = JsonContent.Create(new { monthlyQuota = 2000, rateLimitCapacity = 20, refillRatePerSecond = 2m }),
        };

    // ── Reseller (non-root) is rejected before any Plans call ───────────────────

    [Fact]
    public async Task Reseller_CreatingPlan_Returns403_AndDoesNotForward()
    {
        using var factory = new BffApplicationFactory(); // default: reseller-admin
        using var client = CreateClient(factory);

        var response = await client.SendAsync(CreatePlan());

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        factory.PlansHandler.ForwardedPlanWrite.ShouldBeFalse();
    }

    [Fact]
    public async Task Reseller_EditingPlan_Returns403_AndDoesNotForward()
    {
        using var factory = new BffApplicationFactory(); // default: reseller-admin
        using var client = CreateClient(factory);

        var response = await client.SendAsync(EditPlan());

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        factory.PlansHandler.ForwardedPlanWrite.ShouldBeFalse();
    }

    // ── Root admin is authorized and forwarded to Plans ─────────────────────────

    [Fact]
    public async Task RootAdmin_CreatingPlan_ForwardsToPlans()
    {
        using var factory = new BffApplicationFactory();
        factory.User.Roles = ["root-admin"];
        using var client = CreateClient(factory);

        var response = await client.SendAsync(CreatePlan());

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        factory.PlansHandler.ForwardedPlanWrite.ShouldBeTrue();
    }

    [Fact]
    public async Task RootAdmin_EditingPlan_ForwardsToPlans()
    {
        using var factory = new BffApplicationFactory();
        factory.User.Roles = ["root-admin"];
        using var client = CreateClient(factory);

        var response = await client.SendAsync(EditPlan());

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        factory.PlansHandler.ForwardedPlanWrite.ShouldBeTrue();
    }
}
