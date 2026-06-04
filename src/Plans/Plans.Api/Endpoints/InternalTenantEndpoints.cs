using Plans.Api.Auth;
using Plans.Application.Tenants;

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
            .RequireAuthorization(Policies.Internal);

        return app;
    }
}
