using System.Security.Claims;
using Duende.Bff;

namespace Bff.Plans;

internal static class SubtreeEndpoints
{
    // The logged-in admin's own tenant, minted by Keycloak — the same claim Plans uses for its
    // V1 subtree check (Plans.Api.Auth.Claims.TenantId). Read from the BFF session principal.
    private const string TenantIdClaim = "tenant_id";

    internal static IEndpointRouteBuilder MapSubtreeEndpoints(this IEndpointRouteBuilder app)
    {
        // Returns the tenant subtree for the admin UI (#174), scoped to the logged-in user's own
        // subtree. The BFF resolves the caller's tenant from the session, fetches that subtree from
        // Plans over the Internal-JWT edge, and serves it (optionally re-rooted at a selected node).
        // Tenant isolation is enforced here via the shared containment rule: a node outside the
        // caller's subtree is a 403, and no wider data is ever fetched. The generalized enforcement
        // for mutating actions is the single BFF authorization point in #176a (ADR-012).
        app.MapGet("/api/subtree",
            async (
                Guid? tenantId,
                ClaimsPrincipal user,
                SubtreeResolver subtreeResolver,
                ILoggerFactory loggerFactory,
                CancellationToken ct) =>
            {
                var logger = loggerFactory.CreateLogger("Bff.Subtree");

                if (!Guid.TryParse(user.FindFirstValue(TenantIdClaim), out var callerTenantId))
                {
                    logger.LogWarning("Subtree read denied: session carries no {Claim} claim.", TenantIdClaim);
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "No tenant context on the session.");
                }

                var nodes = await subtreeResolver.GetSubtreeAsync(callerTenantId, ct);
                var effectiveRoot = tenantId ?? callerTenantId;

                // Apply the shared containment rule for the read path: a requested root outside the
                // caller's own subtree yields null → a 403; a cross-tenant read is never served.
                var scoped = SubtreeScope.Scoped(nodes, callerTenantId, effectiveRoot);
                if (scoped is null)
                {
                    logger.LogWarning(
                        "Subtree read denied: caller tenant {Caller} requested {Requested} outside its subtree.",
                        callerTenantId, effectiveRoot);
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "Requested tenant is outside your subtree.");
                }

                return Results.Ok(scoped);
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        return app;
    }
}
