using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Bff.Plans;

/// <summary>
/// Mints the short-lived Internal JWT that authenticates the BFF → Plans edge (#168).
/// Mirrors Enforcement's generator (ADR-009): HS256 over the shared secret, issuer
/// <c>bff</c>, audience <c>plans</c>, 5-minute lifetime. The token proves service identity
/// only — it carries no user, tenant, or role claims, so it can never satisfy Plans'
/// user-facing authorization policies (ADR-010). User authorization stays the BFF's job and
/// lands with the first executing forward endpoint in M8.
/// </summary>
public sealed class InternalJwtGenerator(IOptions<PlansClientOptions> options)
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(5);

    public string Generate()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Value.InternalJwtSecret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: "bff",
            audience: "plans",
            claims: [new Claim(JwtRegisteredClaimNames.Sub, "bff-service")],
            expires: DateTime.UtcNow.Add(TokenLifetime),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
