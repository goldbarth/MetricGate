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

                return await RelayAsync(response, ct);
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

                return await RelayAsync(response, ct);
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        return app;
    }

    // Relays Plans' response to the frontend verbatim — same status, same body. A success carries the
    // created/updated resource or is empty (e.g. 204 No Content); a domain failure carries a
    // ProblemDetails (422/409/404 with a `code`) the frontend maps to a UI message. An empty body
    // relays status only, so a 204 is not turned into an empty 200 with a content type.
    private static async Task<IResult> RelayAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrEmpty(body))
            return Results.StatusCode((int)response.StatusCode);

        var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";
        return Results.Content(body, contentType, statusCode: (int)response.StatusCode);
    }

    private sealed record CreateTenantRequest(string Name, string Type, Guid? ParentId);

    private sealed record MoveTenantRequest(Guid NewParentId);
}
