using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;

namespace Bff.Auth;

/// <summary>
/// Projects Keycloak realm roles (the <c>realm_access.roles</c> array) onto standard role claims so
/// the BFF's authorization layer can gate on them with <see cref="ClaimsPrincipal.IsInRole"/>.
/// Identical to the Plans transformation (Plans.Api.Auth.KeycloakRolesClaimsTransformation) — both
/// tiers read the same claim, keeping the BFF's role gate aligned with V1 (ADR-012).
/// </summary>
internal sealed class KeycloakRolesClaimsTransformation : IClaimsTransformation
{
    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        var realmAccess = principal.FindFirst("realm_access")?.Value;
        if (realmAccess is null)
            return Task.FromResult(principal);

        using var doc = JsonDocument.Parse(realmAccess);
        if (!doc.RootElement.TryGetProperty("roles", out var rolesElement))
            return Task.FromResult(principal);

        var identity = (ClaimsIdentity)principal.Identity!;
        foreach (var role in rolesElement.EnumerateArray())
        {
            var roleName = role.GetString();
            if (roleName is not null && !identity.HasClaim(ClaimTypes.Role, roleName))
                identity.AddClaim(new Claim(ClaimTypes.Role, roleName));
        }

        return Task.FromResult(principal);
    }
}
