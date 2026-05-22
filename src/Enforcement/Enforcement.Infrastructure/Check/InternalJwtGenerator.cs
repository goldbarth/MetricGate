using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Enforcement.Application.Check;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Enforcement.Infrastructure.Check;

public sealed class InternalJwtGenerator(IOptions<PlansClientOptions> options)
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(5);

    public string Generate()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Value.InternalJwtSecret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: "enforcement",
            audience: "plans",
            claims: [new Claim(JwtRegisteredClaimNames.Sub, "enforcement-service")],
            expires: DateTime.UtcNow.Add(TokenLifetime),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
