using Plans.Api.Auth;
using Plans.Application.Plans;
using Plans.Contracts.Plans;

namespace Plans.Api.Endpoints;

internal static class PlanEndpoints
{
    internal static IEndpointRouteBuilder MapPlanEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/plans");

        group.MapPost("/", async (CreatePlanRequest request, PlanService service, CancellationToken ct) =>
        {
            var response = await service.CreateAsync(request, ct);
            return Results.Created($"/api/plans/{response.Id}", response);
        }).RequireAuthorization(Policies.RootAdminOnly);

        group.MapGet("/{id:guid}", async (Guid id, PlanService service, CancellationToken ct) =>
        {
            var response = await service.GetAsync(id, ct);
            return Results.Ok(response);
        }).RequireAuthorization(Policies.TenantAdmin);

        group.MapGet("/", async (Guid? ownerId, PlanService service, CancellationToken ct) =>
        {
            var response = await service.ListAsync(ownerId, ct);
            return Results.Ok(response);
        }).RequireAuthorization(Policies.TenantAdmin);

        group.MapPatch("/{id:guid}", async (Guid id, UpdatePlanRequest request, PlanService service, CancellationToken ct) =>
        {
            var response = await service.UpdateAsync(id, request, ct);
            return Results.Ok(response);
        }).RequireAuthorization(Policies.RootAdminOnly);

        return app;
    }
}
