using System.Security.Claims;
using Duende.Bff;

namespace Bff.Plans;

internal static class EffectivePlanEndpoints
{
    // The logged-in admin's own tenant, minted by Keycloak — the same claim the subtree read uses.
    private const string TenantIdClaim = "tenant_id";

    internal static IEndpointRouteBuilder MapEffectivePlanEndpoints(this IEndpointRouteBuilder app)
    {
        // Returns the effective plan of every tenant in the logged-in admin's own subtree (#181), for the
        // inheritance view. Like the subtree read (#174) this is scoped to the caller's own root by
        // construction — the BFF resolves the caller's tenant from the session and asks Plans for that
        // subtree only, so no foreign data is ever fetched and no per-target containment check is needed.
        // Each tenant's effective plan is its own current assignment (no ancestor inheritance), resolved
        // by the same shared resolver the Enforcement path uses, so the view cannot drift from it. The
        // frontend derives the parent-ceiling relationship by joining these on the loaded subtree.
        app.MapGet("/api/effective-plans",
            async (
                ClaimsPrincipal user,
                IHttpClientFactory httpClientFactory,
                ILoggerFactory loggerFactory,
                CancellationToken ct) =>
            {
                var logger = loggerFactory.CreateLogger("Bff.EffectivePlans");

                if (!Guid.TryParse(user.FindFirstValue(TenantIdClaim), out var callerTenantId))
                {
                    logger.LogWarning("Effective-plans read denied: session carries no {Claim} claim.", TenantIdClaim);
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "No tenant context on the session.");
                }

                var client = httpClientFactory.CreateClient(PlansClientOptions.HttpClientName);
                var response = await client.GetAsync($"/internal/tenants/{callerTenantId}/effective-plans", ct);
                return await PlansEdgeRelay.RelayAsync(response, ct);
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        return app;
    }
}
