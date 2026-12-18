using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Plans.Api.Auth;

/// <summary>
/// Token validation for the Internal scheme. Each trusted internal caller signs its HS256 token
/// with its own key: Enforcement (issuer "enforcement", ADR-009), the BFF (issuer "bff", ADR-010)
/// and the Rails frontend (issuer "web", Rails migration plan decision 3). The signing key is
/// resolved from the token's issuer, so a leaked key of one caller cannot be used to impersonate
/// another. An issuer without a configured key has no key at all; there is no fallback.
/// </summary>
internal static class InternalJwtValidation
{
    internal const string KeysSection = "Internal:Keys";
    internal const string Audience = "plans";

    internal static readonly string[] Issuers = ["enforcement", "bff", "web"];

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
