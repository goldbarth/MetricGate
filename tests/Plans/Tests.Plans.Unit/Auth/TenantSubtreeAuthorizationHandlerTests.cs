using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using NSubstitute;
using Plans.Api.Auth;
using Plans.Domain.Tenants;
using Shouldly;
using ApiClaims = Plans.Api.Auth.Claims;

namespace Tests.Plans.Unit.Auth;

public sealed class TenantSubtreeAuthorizationHandlerTests
{
    private readonly ITenantRepository _repository = Substitute.For<ITenantRepository>();
    private readonly TenantSubtreeAuthorizationHandler _handler;

    private static readonly TenantId CallerTenantId = TenantId.New();
    private static readonly TenantId TargetTenantId = TenantId.New();
    private static readonly TenantId UnrelatedTenantId = TenantId.New();

    public TenantSubtreeAuthorizationHandlerTests()
    {
        _handler = new TenantSubtreeAuthorizationHandler(_repository);
    }

    // ── root-admin bypasses subtree check ─────────────────────────────────────

    [Fact]
    public async Task RootAdmin_Succeeds_ForAnyTarget()
    {
        var context = Context(Principal(Roles.RootAdmin, tenantId: null), TargetTenantId);

        await _handler.HandleAsync(context);

        context.HasSucceeded.ShouldBeTrue();
        await _repository.DidNotReceive().GetAncestorChainAsync(Arg.Any<TenantId>());
    }

    // ── reseller within subtree ───────────────────────────────────────────────

    [Fact]
    public async Task Reseller_Succeeds_WhenCallerIsAncestorOfTarget()
    {
        _repository.GetAncestorChainAsync(Arg.Any<TenantId>())
            .Returns(new List<TenantId> { CallerTenantId, TargetTenantId });

        var context = Context(Principal(Roles.ResellerAdmin, CallerTenantId), TargetTenantId);

        await _handler.HandleAsync(context);

        context.HasSucceeded.ShouldBeTrue();
    }

    [Fact]
    public async Task Reseller_Succeeds_WhenTargetIsOwnTenant()
    {
        _repository.GetAncestorChainAsync(Arg.Any<TenantId>())
            .Returns(new List<TenantId> { CallerTenantId });

        var context = Context(Principal(Roles.ResellerAdmin, CallerTenantId), CallerTenantId);

        await _handler.HandleAsync(context);

        context.HasSucceeded.ShouldBeTrue();
    }

    [Fact]
    public async Task Reseller_Fails_WhenTargetIsOutsideSubtree()
    {
        _repository.GetAncestorChainAsync(Arg.Any<TenantId>())
            .Returns(new List<TenantId> { UnrelatedTenantId, TargetTenantId });

        var context = Context(Principal(Roles.ResellerAdmin, CallerTenantId), TargetTenantId);

        await _handler.HandleAsync(context);

        context.HasSucceeded.ShouldBeFalse();
    }

    // ── missing tenant_id claim ───────────────────────────────────────────────

    [Fact]
    public async Task Reseller_Fails_WhenTenantIdClaimMissing()
    {
        var context = Context(Principal(Roles.ResellerAdmin, tenantId: null), TargetTenantId);

        await _handler.HandleAsync(context);

        context.HasSucceeded.ShouldBeFalse();
        await _repository.DidNotReceive().GetAncestorChainAsync(Arg.Any<TenantId>());
    }

    // ── helpers ───────────────────────────────────────────────────────────────

    private static AuthorizationHandlerContext Context(ClaimsPrincipal principal, TenantId resource)
    {
        var requirement = new TenantSubtreeRequirement();
        return new AuthorizationHandlerContext([requirement], principal, resource);
    }

    private static ClaimsPrincipal Principal(string role, TenantId? tenantId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Role, role),
        };

        if (tenantId is not null)
            claims.Add(new Claim(ApiClaims.TenantId, tenantId.Value.Value.ToString()));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }
}
