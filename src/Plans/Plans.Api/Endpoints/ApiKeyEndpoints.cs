using Plans.Api.Auth;
using Plans.Application.ApiKeys;
using Plans.Contracts.ApiKeys;
using Plans.Domain.Tenants;

namespace Plans.Api.Endpoints;

internal static class ApiKeyEndpoints
{
    internal static IEndpointRouteBuilder MapApiKeyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tenants/{tenantId:guid}/api-keys");

        group.MapPost("/", async (Guid tenantId, CreateApiKeyRequest request, ApiKeyService service, CancellationToken ct) =>
        {
            var response = await service.CreateAsync(new TenantId(tenantId), request, ct);
            return Results.Created($"/api/tenants/{tenantId}/api-keys/{response.Id}", response);
        }).RequireAuthorization(Policies.TenantAdmin);

        return app;
    }
}
