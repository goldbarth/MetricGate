using Plans.Api.Auth;
using Plans.Application.Plans;
using Plans.Contracts.Plans;

namespace Plans.Api.Endpoints;

internal static class InternalPlanEndpoints
{
    internal static IEndpointRouteBuilder MapInternalPlanEndpoints(this IEndpointRouteBuilder app)
    {
        // Internal-only: lists plan definitions (optionally filtered by owner tenant) for a trusted
        // service caller (the BFF, #178). The BFF scopes the read to the caller's subtree before
        // calling here (ADR-012); Plans answers on service identity alone. Internal scheme only.
        app.MapGet("/internal/plans",
            async (Guid? ownerId, PlanService service, CancellationToken ct) =>
            {
                var plans = await service.ListAsync(ownerId, ct);
                return Results.Ok(plans);
            })
            .RequireAuthorization(Policies.Internal);

        // Internal-only: creates a plan definition for a trusted service caller (the BFF, #178). User
        // authorization — the caller must be root-admin — is already enforced at the BFF before this is
        // called (ADR-012); Plans executes on service identity and re-validates only the domain rules
        // (positive limits, owner exists), which surface as ProblemDetails via the domain exception
        // handler. Internal scheme only.
        app.MapPost("/internal/plans",
            async (CreatePlanRequest request, PlanService service, CancellationToken ct) =>
            {
                var response = await service.CreateAsync(request, ct);
                return Results.Created($"/api/plans/{response.Id}", response);
            })
            .RequireAuthorization(Policies.Internal);

        // Internal-only: updates a plan definition's limits for a trusted service caller (the BFF,
        // #178). The root-admin gate is enforced at the BFF (ADR-012); Plans re-validates the limit
        // rules and emits the PlanUpdated outbox event. Internal scheme only.
        app.MapPatch("/internal/plans/{id:guid}",
            async (Guid id, UpdatePlanRequest request, PlanService service, CancellationToken ct) =>
            {
                var response = await service.UpdateAsync(id, request, ct);
                return Results.Ok(response);
            })
            .RequireAuthorization(Policies.Internal);

        return app;
    }
}
