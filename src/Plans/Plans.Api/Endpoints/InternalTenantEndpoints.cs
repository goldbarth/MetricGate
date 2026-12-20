using Plans.Api.Auth;
using Plans.Application.Plans;
using Plans.Application.Tenants;
using Plans.Contracts.Plans;
using Plans.Contracts.Tenants;

namespace Plans.Api.Endpoints;

internal static class InternalTenantEndpoints
{
    internal static IEndpointRouteBuilder MapInternalTenantEndpoints(this IEndpointRouteBuilder app)
    {
        // Internal-only: returns the subtree (root tenant plus all descendants) for a trusted
        // service caller. The BFF uses this to resolve the logged-in admin's subtree, then scopes
        // and serves it to the frontend (#174). User authorization (role + subtree containment)
        // is enforced at the BFF (ADR-012); Plans answers on service identity alone, so this is
        // restricted to the Internal scheme — never a user token.
        app.MapGet("/internal/tenants/{id:guid}/subtree",
            async (Guid id, TenantService service, CancellationToken ct) =>
            {
                var subtree = await service.GetSubtreeAsync(id, ct);
                return Results.Ok(subtree);
            })
            // Declares the response schema in contracts/openapi/plans.json; Rails validates its
            // subtree fixture against it (#254).
            .Produces<IReadOnlyList<TenantResponse>>()
            .RequireAuthorization(Policies.Internal);

        // Internal-only: creates a tenant for a trusted service caller (the BFF, #176b). User
        // authorization — the caller's role and that the chosen parent lies within the caller's
        // subtree — is already enforced at the BFF before this is called (ADR-012); Plans executes
        // on service identity and re-validates only the domain rules (depth, cycle, type), which
        // surface as ProblemDetails via the domain exception handler. Internal scheme only.
        app.MapPost("/internal/tenants",
            async (CreateTenantRequest request, TenantService service, CancellationToken ct) =>
            {
                var response = await service.CreateAsync(request, ct);
                return Results.Created($"/api/tenants/{response.Id}", response);
            })
            .RequireAuthorization(Policies.Internal);

        // Internal-only: moves a tenant to a new parent for a trusted service caller (the BFF,
        // #177). The BFF has already verified that both the moved tenant and the new parent lie
        // within the caller's subtree (ADR-012). Plans executes on service identity and enforces
        // only the domain rules (depth, cycle, type-compatibility) via TenantMoveService.
        app.MapPatch("/internal/tenants/{id:guid}/parent",
            async (Guid id, MoveTenantRequest request, TenantMoveService service, CancellationToken ct) =>
            {
                await service.MoveAsync(id, request, ct);
                return Results.NoContent();
            })
            .RequireAuthorization(Policies.Internal);

        // Internal-only: assigns a plan to a tenant for a trusted service caller (the BFF, #179). User
        // authorization — the caller's role and that the target tenant lies within the caller's subtree
        // — is already enforced at the BFF before this is called (ADR-012); Plans executes on service
        // identity and enforces only the domain rules. The per-tenant ceiling check (a hard limit) is
        // Plans' responsibility and surfaces as a ProblemDetails (plan.exceeds_parent_limit); aggregate
        // overbooking is not an error and rides back in the response's Warning. Internal scheme only.
        app.MapPost("/internal/tenants/{id:guid}/plan",
            async (Guid id, AssignPlanRequest request, PlanAssignmentService service, CancellationToken ct) =>
            {
                var response = await service.AssignAsync(id, request, ct);
                return Results.Ok(response);
            })
            .RequireAuthorization(Policies.Internal);

        // Internal-only: returns the effective plan of every tenant in the subtree rooted at {id} for a
        // trusted service caller (the BFF, #181). Each tenant's effective plan is its own current
        // assignment (no ancestor inheritance), resolved through the same shared resolver the
        // Enforcement-facing key resolution uses, so the admin inheritance view cannot drift from it.
        // User authorization is enforced at the BFF (ADR-012). Internal scheme only.
        app.MapGet("/internal/tenants/{id:guid}/effective-plans",
            async (Guid id, EffectivePlanService service, CancellationToken ct) =>
            {
                var plans = await service.GetSubtreeAsync(id, ct);
                return Results.Ok(plans);
            })
            .RequireAuthorization(Policies.Internal);

        return app;
    }
}
