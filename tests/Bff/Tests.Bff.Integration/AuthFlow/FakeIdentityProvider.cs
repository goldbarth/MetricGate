using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Tests.Bff.Integration.AuthFlow;

/// <summary>
/// A minimal in-process OpenID Connect provider, so the BFF's real authorization-code-with-PKCE flow
/// (login → callback → session → logout, #186) can be driven deterministically without a live Keycloak.
/// It signs an <c>id_token</c> with its own RSA key, exposes a matching static configuration (so no
/// discovery/JWKS network call is made), and serves the back-channel token and userinfo endpoints the
/// OIDC handler calls after it receives the code.
///
/// The front-channel authorize endpoint is never actually hit: a test reads the <c>state</c> and
/// <c>nonce</c> the handler put on the authorize redirect and drives the callback directly, priming
/// <see cref="PendingNonce"/> so the issued <c>id_token</c> carries the nonce the handler will validate.
/// <see cref="FailTokenExchange"/> models an identity provider that rejects the code exchange — the
/// token-acquisition failure this BFF surfaces, since it forwards internal JWTs and never a user token.
/// </summary>
internal sealed class FakeIdentityProvider : IDisposable
{
    public const string Authority = "https://idp.test";
    public const string Subject = "user-1";
    public const string Username = "reseller-admin";

    private readonly RSA _rsa = RSA.Create(2048);
    private readonly RsaSecurityKey _signingKey;
    private readonly string _clientId;

    public FakeIdentityProvider(string clientId)
    {
        _clientId = clientId;
        _signingKey = new RsaSecurityKey(_rsa) { KeyId = "test-key" };
    }

    /// <summary>The nonce the next issued id_token must carry — read off the authorize redirect by the test.</summary>
    public string? PendingNonce { get; set; }

    /// <summary>When true the token endpoint rejects the code exchange with <c>invalid_grant</c>.</summary>
    public bool FailTokenExchange { get; set; }

    /// <summary>The realm roles the userinfo response projects, so authorization-shaped flows can be exercised.</summary>
    public List<string> Roles { get; } = [];

    public OpenIdConnectConfiguration BuildConfiguration()
    {
        var configuration = new OpenIdConnectConfiguration
        {
            Issuer = Authority,
            AuthorizationEndpoint = $"{Authority}/authorize",
            TokenEndpoint = $"{Authority}/token",
            UserInfoEndpoint = $"{Authority}/userinfo",
            EndSessionEndpoint = $"{Authority}/logout",
            JwksUri = $"{Authority}/jwks",
        };
        configuration.SigningKeys.Add(_signingKey);
        return configuration;
    }

    /// <summary>The back-channel the OIDC handler uses for the token and userinfo calls.</summary>
    public HttpClient CreateBackchannel() => new(new BackchannelHandler(this));

    private HttpResponseMessage TokenResponse()
    {
        if (FailTokenExchange)
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = JsonContent.Create(new { error = "invalid_grant" }),
            };
        }

        // No refresh_token is issued: this BFF forwards internal JWTs and never a user access token, so
        // nothing consumes a refresh token, and omitting it keeps logout from reaching for the IdP's
        // revocation endpoint (there is nothing to revoke).
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new
            {
                access_token = "fake-access-token",
                token_type = "Bearer",
                expires_in = 300,
                id_token = IssueIdToken(),
            }),
        };
    }

    private HttpResponseMessage UserInfoResponse()
    {
        var claims = new Dictionary<string, object>
        {
            ["sub"] = Subject,
            ["preferred_username"] = Username,
            ["email"] = $"{Username}@idp.test",
        };
        if (Roles.Count > 0)
        {
            claims["realm_access"] = new { roles = Roles };
        }

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(claims), System.Text.Encoding.UTF8, "application/json"),
        };
    }

    private string IssueIdToken()
    {
        var now = DateTime.UtcNow;
        var identity = new ClaimsIdentity(
        [
            new Claim(JwtRegisteredClaimNames.Sub, Subject),
            new Claim("preferred_username", Username),
            new Claim(JwtRegisteredClaimNames.Nonce, PendingNonce ?? string.Empty),
        ]);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Authority,
            Audience = _clientId,
            Subject = identity,
            IssuedAt = now,
            NotBefore = now.AddMinutes(-1),
            Expires = now.AddMinutes(5),
            SigningCredentials = new SigningCredentials(_signingKey, SecurityAlgorithms.RsaSha256),
        };

        var handler = new JwtSecurityTokenHandler();
        return handler.CreateEncodedJwt(descriptor);
    }

    public void Dispose() => _rsa.Dispose();

    /// <summary>Routes the OIDC handler's back-channel calls to the in-process token and userinfo responders.</summary>
    private sealed class BackchannelHandler(FakeIdentityProvider provider) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            return Task.FromResult(path switch
            {
                "/token" => provider.TokenResponse(),
                "/userinfo" => provider.UserInfoResponse(),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            });
        }
    }
}
