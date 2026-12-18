using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Plans.Api.Auth;

namespace Plans.Api.Endpoints;

internal static class InternalPingEndpoints
{
    internal static IEndpointRouteBuilder MapInternalPingEndpoints(this IEndpointRouteBuilder app)
    {
        // Internal-only edge-health endpoint. It exists to verify the service-to-service
        // edge — that a caller presenting a valid Internal-scheme JWT (issuer "enforcement",
        // "bff" or "web", ADR-009/ADR-010/#242) is accepted — without invoking a real operation or
        // causing side effects. It MUST stay behind Policies.Internal: an anonymous ping
        // would always return 200 and verify nothing. The response echoes the authenticated
        // caller's subject so the verifier can confirm which service was admitted (the
        // Internal scheme keeps raw JWT claim names, so "sub" is read directly).
        app.MapGet("/internal/ping", (ClaimsPrincipal caller) => Results.Ok(new
        {
            caller = caller.FindFirstValue(JwtRegisteredClaimNames.Sub),
        }))
            .RequireAuthorization(Policies.Internal);

        return app;
    }
}
