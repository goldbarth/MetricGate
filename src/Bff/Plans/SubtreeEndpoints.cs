using System.Net.Http.Json;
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
        // Tenant isolation is enforced here: a node outside the caller's subtree is a 403, and no
        // wider data is ever fetched. The hardened, generalized enforcement for mutating actions is
        // the single BFF authorization point in #176a (ADR-012); this read scopes itself.
        app.MapGet("/api/subtree",
            async (
                Guid? tenantId,
                ClaimsPrincipal user,
                IHttpClientFactory httpClientFactory,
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

                var client = httpClientFactory.CreateClient(PlansClientOptions.HttpClientName);
                var nodes = await client.GetFromJsonAsync<List<SubtreeNode>>(
                    $"/internal/tenants/{callerTenantId}/subtree", ct) ?? [];

                var effectiveRoot = tenantId ?? callerTenantId;

                // Containment: the requested root must lie within the caller's own subtree — exactly
                // the set just fetched. Anything else is a cross-tenant read attempt and is refused.
                if (nodes.All(n => n.Id != effectiveRoot))
                {
                    logger.LogWarning(
                        "Subtree read denied: caller tenant {Caller} requested {Requested} outside its subtree.",
                        callerTenantId, effectiveRoot);
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "Requested tenant is outside your subtree.");
                }

                return Results.Ok(RootedAt(nodes, effectiveRoot));
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        return app;
    }

    // The subtree rooted at 'root' from the caller-subtree node set, walked by ParentId adjacency.
    private static List<SubtreeNode> RootedAt(List<SubtreeNode> nodes, Guid root)
    {
        var childrenByParent = nodes
            .Where(n => n.ParentId is not null)
            .ToLookup(n => n.ParentId!.Value);

        var result = new List<SubtreeNode> { nodes.First(n => n.Id == root) };
        var queue = new Queue<Guid>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            foreach (var child in childrenByParent[queue.Dequeue()])
            {
                result.Add(child);
                queue.Enqueue(child.Id);
            }
        }

        return result;
    }

    private sealed record SubtreeNode(Guid Id, string Name, string Type, Guid? ParentId, DateTimeOffset CreatedAt);
}
