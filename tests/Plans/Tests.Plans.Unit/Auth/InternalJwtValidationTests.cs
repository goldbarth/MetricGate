using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Plans.Api.Auth;
using Shouldly;

namespace Tests.Plans.Unit.Auth;

public sealed class InternalJwtValidationTests
{
    private const string EnforcementKey = "unit-test-enforcement-key-0123456789abcdef";
    private const string BffKey = "unit-test-bff-key-0123456789abcdef-0123";
    private const string WebKey = "unit-test-web-key-0123456789abcdef-0123";

    private static readonly Dictionary<string, string?> AllKeys = new()
    {
        ["Internal:Keys:enforcement"] = EnforcementKey,
        ["Internal:Keys:bff"] = BffKey,
        ["Internal:Keys:web"] = WebKey,
    };

    [Theory]
    [InlineData("enforcement", EnforcementKey)]
    [InlineData("bff", BffKey)]
    [InlineData("web", WebKey)]
    public async Task AcceptsTokenSignedWithOwnIssuerKey(string issuer, string key)
    {
        var result = await ValidateAsync(AllKeys, Token(issuer, key));

        result.IsValid.ShouldBeTrue(result.Exception?.Message);
    }

    [Theory]
    [InlineData("enforcement", WebKey)]
    [InlineData("enforcement", BffKey)]
    [InlineData("bff", WebKey)]
    [InlineData("web", EnforcementKey)]
    [InlineData("web", BffKey)]
    public async Task RejectsTokenSignedWithAnotherIssuersKey(string issuer, string key)
    {
        var result = await ValidateAsync(AllKeys, Token(issuer, key));

        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task RejectsUnknownIssuerEvenWhenSignedWithAKnownKey()
    {
        var result = await ValidateAsync(AllKeys, Token("intruder", WebKey));

        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task RejectsWrongAudience()
    {
        var result = await ValidateAsync(AllKeys, Token("web", WebKey, audience: "usage"));

        result.IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task RejectsIssuerWithEmptyOrMissingKeyWithoutFallback(string? webKey)
    {
        // The web key is empty/missing while the other issuers' keys are configured. A web token
        // signed with any of those keys (or the would-be web key) must not validate.
        var keys = new Dictionary<string, string?>(AllKeys) { ["Internal:Keys:web"] = webKey };
        if (webKey is null)
        {
            keys.Remove("Internal:Keys:web");
        }

        foreach (var signingKey in new[] { EnforcementKey, BffKey, WebKey })
        {
            var result = await ValidateAsync(keys, Token("web", signingKey));
            result.IsValid.ShouldBeFalse($"web token signed with '{signingKey}' was accepted");
        }

        (await ValidateAsync(keys, Token("enforcement", EnforcementKey))).IsValid.ShouldBeTrue();
    }

    private static Task<TokenValidationResult> ValidateAsync(Dictionary<string, string?> keys, string token)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(keys).Build();
        var parameters = InternalJwtValidation.CreateParameters(configuration);
        return new JsonWebTokenHandler().ValidateTokenAsync(token, parameters);
    }

    private static string Token(string issuer, string key, string audience = "plans") =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, $"{issuer}-service")]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256),
        });
}
