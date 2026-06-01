using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Tests.Usage.Integration.Infrastructure;

/// <summary>
/// Test authentication scheme that builds the caller's principal from request
/// headers, standing in for Keycloak: <c>X-Test-Tenant</c> becomes the
/// <c>tenant_id</c> claim and <c>X-Test-Roles</c> (comma-separated) become role
/// claims. A request with neither header is treated as unauthenticated.
/// </summary>
internal sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";
    public const string TenantHeader = "X-Test-Tenant";
    public const string RolesHeader = "X-Test-Roles";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var hasTenant = Request.Headers.TryGetValue(TenantHeader, out var tenant);
        var hasRoles = Request.Headers.TryGetValue(RolesHeader, out var roles);

        if (!hasTenant && !hasRoles)
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new List<Claim>();
        if (hasTenant && !string.IsNullOrWhiteSpace(tenant))
            claims.Add(new Claim("tenant_id", tenant.ToString()));

        if (hasRoles)
        {
            foreach (var role in roles.ToString()
                         .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
