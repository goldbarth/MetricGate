using System.Net.Http.Json;
using System.Security.Claims;
using Bff.Auth;
using Duende.Bff;

namespace Bff.Plans;

internal static class PlanEndpoints
{
    internal static IEndpointRouteBuilder MapPlanEndpoints(this IEndpointRouteBuilder app)
    {
        // List plan definitions for an owner tenant (#178). A read, scoped to the caller's subtree:
        // the owner tenant must lie within the caller's subtree (ADR-012), so a reseller never sees a
        // foreign tenant's plans; root-admin spans the whole hierarchy. Only on success is Plans called
        // over the Internal-JWT edge and its list relayed verbatim.
        app.MapGet("/api/plans",
            async (
                Guid? ownerId,
                ClaimsPrincipal user,
                AdminAuthorizationService authorization,
                IHttpClientFactory httpClientFactory,
                CancellationToken ct) =>
            {
                // The plans view is always scoped to a selected owner tenant; a missing owner is a
                // client error rather than an implicit "all plans" read.
                if (ownerId is not { } owner)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "An owner tenant must be selected.");
                }

                if (!await authorization.IsAuthorizedAsync(user, Roles.TenantAdmin, owner, ct))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "You are not allowed to view this tenant's plans.");
                }

                var client = httpClientFactory.CreateClient(PlansClientOptions.HttpClientName);
                var response = await client.GetAsync($"/internal/plans?ownerId={owner}", ct);
                return await PlansEdgeRelay.RelayAsync(response, ct);
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        // Create a plan definition (#178). Plan-catalog authoring is root-admin only (V1 parity): the
        // BFF gates the caller's role BEFORE any Plans call (ADR-012) — a non-root caller is rejected
        // with 403 here and Plans is never touched. Only on success is Plans called with a pure Internal
        // JWT; it re-validates the domain rules (positive limits, owner exists) and its ProblemDetails
        // are relayed verbatim. AsBffApiEndpoint enforces the anti-forgery header (#167).
        app.MapPost("/api/plans",
            async (
                CreatePlanRequest request,
                ClaimsPrincipal user,
                AdminAuthorizationService authorization,
                IHttpClientFactory httpClientFactory,
                CancellationToken ct) =>
            {
                // Role-only gate: plan definition is root-admin only, with no per-tenant target.
                if (!await authorization.IsAuthorizedAsync(user, Roles.RootAdminOnly, targetTenantId: null, ct))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "You are not allowed to create plan definitions.");
                }

                var client = httpClientFactory.CreateClient(PlansClientOptions.HttpClientName);
                var response = await client.PostAsJsonAsync("/internal/plans", request, ct);
                return await PlansEdgeRelay.RelayAsync(response, ct);
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        // Edit a plan definition's limits (#178). Same root-admin gate as create — a non-root caller is
        // rejected with 403 before any Plans call (ADR-012). On success Plans re-validates the limit
        // rules and emits its PlanUpdated event; the response is relayed verbatim.
        app.MapPatch("/api/plans/{id:guid}",
            async (
                Guid id,
                UpdatePlanRequest request,
                ClaimsPrincipal user,
                AdminAuthorizationService authorization,
                IHttpClientFactory httpClientFactory,
                CancellationToken ct) =>
            {
                if (!await authorization.IsAuthorizedAsync(user, Roles.RootAdminOnly, targetTenantId: null, ct))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "You are not allowed to edit plan definitions.");
                }

                var client = httpClientFactory.CreateClient(PlansClientOptions.HttpClientName);
                var response = await client.PatchAsJsonAsync($"/internal/plans/{id}", request, ct);
                return await PlansEdgeRelay.RelayAsync(response, ct);
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        return app;
    }

    private sealed record CreatePlanRequest(
        Guid OwnerTenantId,
        string Name,
        int MonthlyQuota,
        int RateLimitCapacity,
        decimal RefillRatePerSecond);

    private sealed record UpdatePlanRequest(
        int MonthlyQuota,
        int RateLimitCapacity,
        decimal RefillRatePerSecond);
}
