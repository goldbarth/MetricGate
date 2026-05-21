using Plans.Api.Auth;
using Plans.Application.ApiKeys;
using Plans.Contracts.ApiKeys;
using Plans.Domain.ApiKeys;
using Plans.Domain.Tenants;

namespace Plans.Api.Endpoints;

internal static class ApiKeyEndpoints
{
    internal static IEndpointRouteBuilder MapApiKeyEndpoints(this IEndpointRouteBuilder app)
    {
        var tenantGroup = app.MapGroup("/api/tenants/{tenantId:guid}/api-keys");

        tenantGroup.MapPost("/", async (Guid tenantId, CreateApiKeyRequest request, ApiKeyService service, CancellationToken ct) =>
        {
            var response = await service.CreateAsync(new TenantId(tenantId), request, ct);
            return Results.Created($"/api/tenants/{tenantId}/api-keys/{response.Id}", response);
        }).RequireAuthorization(Policies.TenantAdmin);

        var keyGroup = app.MapGroup("/api/api-keys");

        keyGroup.MapPost("/{keyId:guid}/rotate", async (Guid keyId, ApiKeyService service, CancellationToken ct) =>
        {
            var response = await service.RotateAsync(new ApiKeyId(keyId), ct);
            return Results.Ok(response);
        }).RequireAuthorization(Policies.TenantAdmin);

        keyGroup.MapDelete("/{keyId:guid}", async (Guid keyId, ApiKeyService service, CancellationToken ct) =>
        {
            await service.RevokeAsync(new ApiKeyId(keyId), ct);
            return Results.NoContent();
        }).RequireAuthorization(Policies.TenantAdmin);

        return app;
    }
}
