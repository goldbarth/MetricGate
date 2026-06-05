using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace Tests.Bff.Integration;

/// <summary>
/// End-to-end authorization tests for the tenant move endpoint (#177), driving real HTTP through the
/// full BFF pipeline (auth, Duende.BFF anti-forgery, the move endpoint, the AdminAuthorizationService).
/// A move is authorized on BOTH ends (ADR-012): the moved tenant and the target parent must each lie
/// within the caller's subtree. Either end being foreign is a 403 at the BFF, with no move forwarded to
/// Plans. The Plans edge is stubbed; only the BFF's own enforcement is under test.
/// </summary>
public sealed class TenantMoveAuthorizationTests
{
    // Duende.BFF anti-forgery requires this static header on every mutating (BFF API) endpoint (#167).
    private const string CsrfHeaderName = "X-CSRF";
    private const string CsrfHeaderValue = "1";

    private static HttpClient CreateClient(BffApplicationFactory factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(CsrfHeaderName, CsrfHeaderValue);
        return client;
    }

    private static HttpRequestMessage Move(Guid tenantId, Guid newParentId) =>
        new(HttpMethod.Patch, $"/api/tenants/{tenantId}/parent")
        {
            Content = JsonContent.Create(new { newParentId }),
        };

    [Fact]
    public async Task Reseller_MovingTenantOutsideItsSubtree_Returns403_AndDoesNotForward()
    {
        using var factory = new BffApplicationFactory();
        using var client = CreateClient(factory);

        // The moved tenant itself is foreign — the first end of the move check fails.
        var response = await client.SendAsync(Move(Hierarchy.Foreign, Hierarchy.InSubtree));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        factory.PlansHandler.ForwardedMove.ShouldBeFalse();
    }

    [Fact]
    public async Task Reseller_MovingTenantUnderForeignParent_Returns403_AndDoesNotForward()
    {
        using var factory = new BffApplicationFactory();
        using var client = CreateClient(factory);

        // The moved tenant is in-subtree but the target parent is foreign — the second end fails.
        var response = await client.SendAsync(Move(Hierarchy.InSubtree, Hierarchy.Foreign));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        factory.PlansHandler.ForwardedMove.ShouldBeFalse();
    }

    [Fact]
    public async Task Reseller_MovingWithinItsSubtree_ForwardsToPlans()
    {
        using var factory = new BffApplicationFactory();
        using var client = CreateClient(factory);

        // Both ends are within the caller's subtree — the BFF forwards to Plans, which answers 204.
        var response = await client.SendAsync(Move(Hierarchy.InSubtree, Hierarchy.Caller));

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        factory.PlansHandler.ForwardedMove.ShouldBeTrue();
    }
}
