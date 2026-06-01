using Plans.Api.Auth;
using Plans.Application.Resolution;

namespace Plans.Api.Endpoints;

internal static class ResolutionEndpoints
{
    internal static IEndpointRouteBuilder MapResolutionEndpoints(this IEndpointRouteBuilder app)
    {
        // Internal-only: resolves an API key hash to tenant + effective plan limits
        // for the Enforcement cache-miss path. Restricted to the Internal token scheme.
        app.MapGet("/internal/resolve/{keyHash}",
            async (string keyHash, ApiKeyResolutionService service, CancellationToken ct) =>
            {
                var resolution = await service.ResolveAsync(keyHash, ct);
                return resolution is null ? Results.NotFound() : Results.Ok(resolution);
            })
            .RequireAuthorization(Policies.Internal);

        return app;
    }
}
