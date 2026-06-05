using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace Tests.Bff.Integration;

/// <summary>
/// End-to-end authorization tests for the plan-assignment endpoint (#179), driving real HTTP through
/// the full BFF pipeline. The BFF authorizes first (ADR-012): the target tenant must lie within the
/// caller's subtree and the caller must hold the assigning role (ResellerOrAbove). A target outside the
/// caller's subtree is a 403 BEFORE any Plans call. An authorized assignment is forwarded to Plans,
/// where the per-tenant ceiling check then runs (not exercised here — the Plans edge is stubbed). Only
/// the BFF's own enforcement is under test.
/// </summary>
public sealed class PlanAssignmentAuthorizationTests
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

    private static HttpRequestMessage AssignPlan(Guid tenantId) =>
        new(HttpMethod.Post, $"/api/tenants/{tenantId}/plan")
        {
            Content = JsonContent.Create(new { planId = PlanId }),
        };

    [Fact]
    public async Task Reseller_AssigningToForeignTenant_Returns403_AndDoesNotForward()
    {
        using var factory = new BffApplicationFactory(); // default: reseller-admin, subtree = Caller + InSubtree
        using var client = CreateClient(factory);

        // The target tenant is outside the caller's subtree — rejected before any Plans assignment call.
        var response = await client.SendAsync(AssignPlan(Hierarchy.Foreign));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        factory.PlansHandler.ForwardedAssignment.ShouldBeFalse();
    }

    [Fact]
    public async Task Reseller_AssigningWithinItsSubtree_ForwardsToPlans()
    {
        using var factory = new BffApplicationFactory();
        using var client = CreateClient(factory);

        // The target tenant is within the caller's subtree — the BFF forwards to Plans, which answers 200.
        var response = await client.SendAsync(AssignPlan(Hierarchy.InSubtree));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        factory.PlansHandler.ForwardedAssignment.ShouldBeTrue();
    }
}
