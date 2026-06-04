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

                // Relay Plans' status and body verbatim — success (201 + created tenant) or a domain
                // ProblemDetails (422/409/404 with a `code`) the frontend maps to a UI message.
                var body = await response.Content.ReadAsStringAsync(ct);
                var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";
                return Results.Content(body, contentType, statusCode: (int)response.StatusCode);
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        return app;
    }

    private sealed record CreateTenantRequest(string Name, string Type, Guid? ParentId);
}
