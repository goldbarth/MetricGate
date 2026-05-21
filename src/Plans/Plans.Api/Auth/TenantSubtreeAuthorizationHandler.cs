using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Plans.Domain.Tenants;

namespace Plans.Api.Auth;

internal sealed class TenantSubtreeAuthorizationHandler(ITenantRepository repository)
    : IAuthorizationHandler
{
    public async Task HandleAsync(AuthorizationHandlerContext context)
    {
        foreach (var requirement in context.Requirements.OfType<TenantSubtreeRequirement>())
        {
            if (context.Resource is not TenantId resource)
                continue;

            await HandleRequirementAsync(context, requirement, resource);
        }
    }

    private async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        TenantSubtreeRequirement requirement,
        TenantId resource)
    {
        if (context.User.IsInRole(Roles.RootAdmin))
        {
            context.Succeed(requirement);
            return;
        }

        var tenantIdClaim = context.User.FindFirstValue(Claims.TenantId);
        if (tenantIdClaim is null || !Guid.TryParse(tenantIdClaim, out var callerGuid))
        {
            context.Fail();
            return;
        }

        var callerTenantId = new TenantId(callerGuid);
        var ancestorChain = await repository.GetAncestorChainAsync(resource);

        if (ancestorChain.Contains(callerTenantId))
            context.Succeed(requirement);
        else
            context.Fail();
    }
}
