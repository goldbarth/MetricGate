using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using NSubstitute;
using Shouldly;
using Usage.Api.Auth;
using Usage.Application.Hierarchy;

namespace Tests.Usage.Unit.Auth;

public sealed class TenantSubtreeAuthorizationHandlerTests
{
    private readonly ITenantHierarchyQuery _hierarchy = Substitute.For<ITenantHierarchyQuery>();

    [Fact]
    public async Task RootAdmin_Succeeds_WithoutHierarchyLookup()
    {
        var resource = Guid.NewGuid();
        var context = Context(User(role: Roles.RootAdmin), resource);

        await new TenantSubtreeAuthorizationHandler(_hierarchy).HandleAsync(context);

        context.HasSucceeded.ShouldBeTrue();
        await _hierarchy.DidNotReceiveWithAnyArgs().IsAncestorOrSelfAsync(default, default);
    }

    [Fact]
    public async Task CallerInAncestorChain_Succeeds()
    {
        var caller = Guid.NewGuid();
        var resource = Guid.NewGuid();
        _hierarchy.IsAncestorOrSelfAsync(caller, resource).Returns(true);

        var context = Context(User(tenantId: caller), resource);
        await new TenantSubtreeAuthorizationHandler(_hierarchy).HandleAsync(context);

        context.HasSucceeded.ShouldBeTrue();
    }

    [Fact]
    public async Task CallerOutsideSubtree_Fails()
    {
        var caller = Guid.NewGuid();
        var resource = Guid.NewGuid();
        _hierarchy.IsAncestorOrSelfAsync(caller, resource).Returns(false);

        var context = Context(User(tenantId: caller), resource);
        await new TenantSubtreeAuthorizationHandler(_hierarchy).HandleAsync(context);

        context.HasSucceeded.ShouldBeFalse();
        context.HasFailed.ShouldBeTrue();
    }

    [Fact]
    public async Task MissingTenantClaim_Fails()
    {
        var context = Context(User(), Guid.NewGuid());

        await new TenantSubtreeAuthorizationHandler(_hierarchy).HandleAsync(context);

        context.HasSucceeded.ShouldBeFalse();
        context.HasFailed.ShouldBeTrue();
    }

    private static AuthorizationHandlerContext Context(ClaimsPrincipal user, Guid resource) =>
        new([new TenantSubtreeRequirement()], user, resource);

    private static ClaimsPrincipal User(Guid? tenantId = null, string? role = null)
    {
        var claims = new List<Claim>();
        if (tenantId is { } t)
            claims.Add(new Claim(Claims.TenantId, t.ToString()));
        if (role is { } r)
            claims.Add(new Claim(ClaimTypes.Role, r));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "test"));
    }
}
