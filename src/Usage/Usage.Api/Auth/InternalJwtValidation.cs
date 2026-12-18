using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Usage.Api.Auth;

/// <summary>
/// Token validation for the Internal scheme. The Rails frontend (issuer "web", Rails migration
/// plan decisions 2 and 3) signs its HS256 token with its own key, the same <c>web</c> secret
/// Plans validates. The signing key is resolved from the token's issuer; an issuer without a
/// configured key has no key at all, so its tokens are rejected.
/// </summary>
internal static class InternalJwtValidation
{
    internal const string KeysSection = "Internal:Keys";
    internal const string Audience = "usage";

    internal static readonly string[] Issuers = ["web"];

    internal static TokenValidationParameters CreateParameters(IConfiguration configuration)
    {
        var keys = LoadKeys(configuration);

        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuers = Issuers,
            ValidateAudience = true,
            ValidAudience = Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeyResolver = (_, securityToken, _, _) =>
                securityToken?.Issuer is { } issuer && keys.TryGetValue(issuer, out var key)
                    ? [key]
                    : [],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    }

    private static Dictionary<string, SecurityKey> LoadKeys(IConfiguration configuration)
    {
        var keys = new Dictionary<string, SecurityKey>(StringComparer.Ordinal);

        foreach (var issuer in Issuers)
        {
            var secret = configuration[$"{KeysSection}:{issuer}"];
            if (!string.IsNullOrEmpty(secret))
            {
                keys[issuer] = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
            }
        }

        return keys;
    }
}
