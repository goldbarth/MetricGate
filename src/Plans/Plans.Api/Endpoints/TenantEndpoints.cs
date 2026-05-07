using Plans.Application.Plans;
using Plans.Application.Tenants;
using Plans.Contracts.Plans;
using Plans.Contracts.Tenants;


namespace Plans.Api.Endpoints;

internal static class TenantEndpoints
{
    internal static IEndpointRouteBuilder MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tenants");

        group.MapPost("/", async (CreateTenantRequest request, TenantService service, CancellationToken ct) =>
        {
            var response = await service.CreateAsync(request, ct);
            return Results.Created($"/api/tenants/{response.Id}", response);
        });

        group.MapGet("/{id:guid}", async (Guid id, TenantService service, CancellationToken ct) =>
        {
            var response = await service.GetAsync(id, ct);
            return Results.Ok(response);
        });

        group.MapGet("/", async (Guid? parentId, TenantService service, CancellationToken ct) =>
        {
            var response = await service.ListAsync(parentId, ct);
            return Results.Ok(response);
        });

        group.MapDelete("/{id:guid}", async (Guid id, TenantService service, CancellationToken ct) =>
        {
            await service.DeleteAsync(id, ct);
            return Results.NoContent();
        });

        group.MapPatch("/{id:guid}/parent", async (
            Guid id,
            MoveTenantRequest request,
            TenantMoveService service,
            CancellationToken ct) =>
        {
            await service.MoveAsync(id, request, ct);
            return Results.NoContent();
        });

        group.MapPost("/{id:guid}/plan", async (
            Guid id,
            AssignPlanRequest request,
            PlanAssignmentService service,
            CancellationToken ct) =>
        {
            var response = await service.AssignAsync(id, request, ct);
            return Results.Ok(response);
        });

        return app;
    }
}
