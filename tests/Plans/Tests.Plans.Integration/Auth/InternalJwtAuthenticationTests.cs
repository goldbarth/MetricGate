using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Tests.Plans.Integration.Infrastructure;
using F = Tests.Plans.Integration.Infrastructure.PlansWebApplicationFactory;

namespace Tests.Plans.Integration.Auth;

/// <summary>
/// The Internal scheme resolves the signing key per issuer (#242): each caller is admitted only
/// with its own key, and a token claiming one issuer but signed with another's key is rejected.
/// </summary>
[Collection("Plans Integration")]
public sealed class InternalJwtAuthenticationTests(PlansWebApplicationFactory factory)
{
    private const string Endpoint = "/internal/ping";
    private static readonly string[] KeycloakRoles = ["root-admin"];

    [Fact]
    public async Task WebTokenSignedWithWebKeyIsAccepted()
    {
        var response = await GetAsync(SymmetricToken("web", F.WebInternalKey));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("caller").GetString().ShouldBe("web-service");
    }

    [Fact]
    public async Task WebTokenSignedWithWrongKeyIsRejected()
    {
        var response = await GetAsync(SymmetricToken("web", "not-the-web-key-0123456789-abcdef-0123"));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task EnforcementTokenSignedWithWebKeyIsRejected()
    {
        var response = await GetAsync(SymmetricToken("enforcement", F.WebInternalKey));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task KeycloakUserTokenIsRejected()
    {
        using var rsa = RSA.Create(2048);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "http://localhost:9999/realms/test",
            Audience = "metricgate-admin",
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, "user-1")]),
            Claims = new Dictionary<string, object>
            {
                ["realm_access"] = new Dictionary<string, object> { ["roles"] = KeycloakRoles },
            },
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(new RsaSecurityKey(rsa), SecurityAlgorithms.RsaSha256),
        });

        var response = await GetAsync(token);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UnknownIssuerIsRejected()
    {
        var response = await GetAsync(SymmetricToken("intruder", F.WebInternalKey));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("enforcement", F.EnforcementInternalKey)]
    [InlineData("bff", F.BffInternalKey)]
    public async Task ExistingCallersSignedWithOwnKeyAreStillAccepted(string issuer, string key)
    {
        var response = await GetAsync(SymmetricToken(issuer, key));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task<HttpResponseMessage> GetAsync(string token)
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.GetAsync(Endpoint);
    }

    private static string SymmetricToken(string issuer, string key) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = "plans",
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, $"{issuer}-service")]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256),
        });
}
