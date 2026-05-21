using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Plans.Api.Auth;
using Shouldly;

namespace Tests.Plans.Unit.Auth;

public sealed class AuthorizationPoliciesTests
{
    private readonly IAuthorizationService _auth;

    public AuthorizationPoliciesTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMetricGatePolicies();
        _auth = services.BuildServiceProvider().GetRequiredService<IAuthorizationService>();
    }

    // ── RootAdminOnly ─────────────────────────────────────────────────────────

    [Fact]
    public async Task RootAdminOnly_Allows_RootAdmin()
    {
        var result = await _auth.AuthorizeAsync(Principal(Roles.RootAdmin), Policies.RootAdminOnly);
        result.Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData(Roles.ResellerAdmin)]
    [InlineData(Roles.CustomerAdmin)]
    public async Task RootAdminOnly_Rejects_NonRoot(string role)
    {
        var result = await _auth.AuthorizeAsync(Principal(role), Policies.RootAdminOnly);
        result.Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task RootAdminOnly_Rejects_Unauthenticated()
    {
        var result = await _auth.AuthorizeAsync(AnonymousPrincipal(), Policies.RootAdminOnly);
        result.Succeeded.ShouldBeFalse();
    }

    // ── ResellerOrAbove ───────────────────────────────────────────────────────

    [Theory]
    [InlineData(Roles.RootAdmin)]
    [InlineData(Roles.ResellerAdmin)]
    public async Task ResellerOrAbove_Allows_ResellerAndAbove(string role)
    {
        var result = await _auth.AuthorizeAsync(Principal(role), Policies.ResellerOrAbove);
        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task ResellerOrAbove_Rejects_CustomerAdmin()
    {
        var result = await _auth.AuthorizeAsync(Principal(Roles.CustomerAdmin), Policies.ResellerOrAbove);
        result.Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task ResellerOrAbove_Rejects_Unauthenticated()
    {
        var result = await _auth.AuthorizeAsync(AnonymousPrincipal(), Policies.ResellerOrAbove);
        result.Succeeded.ShouldBeFalse();
    }

    // ── TenantAdmin ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData(Roles.RootAdmin)]
    [InlineData(Roles.ResellerAdmin)]
    [InlineData(Roles.CustomerAdmin)]
    public async Task TenantAdmin_Allows_AnyAdminRole(string role)
    {
        var result = await _auth.AuthorizeAsync(Principal(role), Policies.TenantAdmin);
        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task TenantAdmin_Rejects_Unauthenticated()
    {
        var result = await _auth.AuthorizeAsync(AnonymousPrincipal(), Policies.TenantAdmin);
        result.Succeeded.ShouldBeFalse();
    }

    // ── helpers ───────────────────────────────────────────────────────────────

    private static ClaimsPrincipal Principal(string role)
    {
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, role),
        ], authenticationType: "Test");
        return new ClaimsPrincipal(identity);
    }

    private static ClaimsPrincipal AnonymousPrincipal() =>
        new(new ClaimsIdentity());
}
