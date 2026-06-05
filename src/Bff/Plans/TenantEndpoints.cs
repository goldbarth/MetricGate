using System.Net.Http.Json;
using System.Security.Claims;
using Bff.Auth;
using Duende.Bff;

namespace Bff.Plans;

internal static class TenantEndpoints
{
    internal static IEndpointRouteBuilder MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        // Create a tenant (#176b). The BFF is the single user-authorization point (ADR-012): it
        // gates the caller's role (ResellerOrAbove) and checks that the chosen parent lies within
        // the caller's subtree BEFORE any Plans call. Only on success is Plans called with a pure
        // Internal JWT (no user claims) at the internal write endpoint; Plans re-validates the
        // domain rules (depth/cycle/type) and its ProblemDetails are relayed verbatim so the
        // frontend can render comprehensible messages. AsBffApiEndpoint enforces the anti-forgery
        // header (#167) on this mutating call.
        app.MapPost("/api/tenants",
            async (
                CreateTenantRequest request,
                ClaimsPrincipal user,
                AdminAuthorizationService authorization,
                IHttpClientFactory httpClientFactory,
                CancellationToken ct) =>
            {
                // This flow creates sub-tenants under a parent; root creation (no parent) is
                // root-admin-only and out of scope here. A missing parent is a client error.
                if (request.ParentId is not { } parentId)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "A parent tenant must be selected.");
                }

                // Authorization: role gate + the chosen parent must be within the caller's subtree.
                // A failed check is a 403 here — no Plans call is made (ADR-012).
                if (!await authorization.IsAuthorizedAsync(user, Roles.ResellerOrAbove, parentId, ct))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "You are not allowed to create a tenant here.");
                }

                var client = httpClientFactory.CreateClient(PlansClientOptions.HttpClientName);
                var response = await client.PostAsJsonAsync("/internal/tenants", request, ct);

                return await PlansEdgeRelay.RelayAsync(response, ct);
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        // Move a tenant to a new parent (#177). The BFF is the single user-authorization point
        // (ADR-012) and enforces containment on BOTH ends of the move: the moved tenant and the
        // target parent must each lie within the caller's subtree. A move that would pull a tenant
        // out of, or into, a foreign subtree is rejected here with 403 — no Plans call is made. The
        // two checks are distinct so the rejection names which end failed. Only on success is Plans
        // called with a pure Internal JWT at the internal parent endpoint; Plans re-validates the
        // domain rules (depth/cycle/type) and its ProblemDetails are relayed verbatim. AsBffApiEndpoint
        // enforces the anti-forgery header (#167) on this mutating call.
        app.MapPatch("/api/tenants/{id:guid}/parent",
            async (
                Guid id,
                MoveTenantRequest request,
                ClaimsPrincipal user,
                AdminAuthorizationService authorization,
                IHttpClientFactory httpClientFactory,
                CancellationToken ct) =>
            {
                // The moved tenant must lie within the caller's subtree (role gate + containment).
                if (!await authorization.IsAuthorizedAsync(user, Roles.ResellerOrAbove, id, ct))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "You are not allowed to move this tenant.");
                }

                // The target parent must also lie within the caller's subtree — a move cannot push a
                // tenant into a foreign subtree.
                if (!await authorization.IsAuthorizedAsync(user, Roles.ResellerOrAbove, request.NewParentId, ct))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "You are not allowed to move a tenant under this parent.");
                }

                var client = httpClientFactory.CreateClient(PlansClientOptions.HttpClientName);
                var response = await client.PatchAsJsonAsync($"/internal/tenants/{id}/parent", request, ct);

                return await PlansEdgeRelay.RelayAsync(response, ct);
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        // Assign a plan to a tenant (#179). The BFF is the single user-authorization point (ADR-012):
        // it gates the caller's role (ResellerOrAbove) and checks that the target tenant lies within the
        // caller's subtree BEFORE any Plans call — a failed check is a 403 here and Plans is never
        // touched. This authorization (may this user assign to this tenant at all?) is distinct from and
        // precedes the per-tenant ceiling check, which remains Plans' domain rule: on an authorized
        // assignment Plans either succeeds (200, with an optional overbooking Warning) or rejects with a
        // ceiling ProblemDetails (plan.exceeds_parent_limit). Both are relayed verbatim. AsBffApiEndpoint
        // enforces the anti-forgery header (#167).
        app.MapPost("/api/tenants/{id:guid}/plan",
            async (
                Guid id,
                AssignPlanRequest request,
                ClaimsPrincipal user,
                AdminAuthorizationService authorization,
                IHttpClientFactory httpClientFactory,
                CancellationToken ct) =>
            {
                if (!await authorization.IsAuthorizedAsync(user, Roles.ResellerOrAbove, id, ct))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "You are not allowed to assign a plan to this tenant.");
                }

                var client = httpClientFactory.CreateClient(PlansClientOptions.HttpClientName);
                var response = await client.PostAsJsonAsync($"/internal/tenants/{id}/plan", request, ct);

                return await PlansEdgeRelay.RelayAsync(response, ct);
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        return app;
    }

    private sealed record CreateTenantRequest(string Name, string Type, Guid? ParentId);

    private sealed record AssignPlanRequest(Guid PlanId);

    private sealed record MoveTenantRequest(Guid NewParentId);
}
