using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Usage.Application.Hierarchy;

namespace Usage.Api.Auth;

internal sealed class TenantSubtreeAuthorizationHandler(ITenantHierarchyQuery hierarchy)
    : IAuthorizationHandler
{
    public async Task HandleAsync(AuthorizationHandlerContext context)
    {
        foreach (var requirement in context.Requirements.OfType<TenantSubtreeRequirement>())
        {
            if (context.Resource is not Guid resource)
                continue;

            await HandleRequirementAsync(context, requirement, resource);
        }
    }

    private async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        TenantSubtreeRequirement requirement,
        Guid resource)
    {
        if (context.User.IsInRole(Roles.RootAdmin))
        {
            context.Succeed(requirement);
            return;
        }

        var tenantIdClaim = context.User.FindFirstValue(Claims.TenantId);
        if (tenantIdClaim is null || !Guid.TryParse(tenantIdClaim, out var callerTenantId))
        {
            context.Fail();
            return;
        }

        if (await hierarchy.IsAncestorOrSelfAsync(callerTenantId, resource))
            context.Succeed(requirement);
        else
            context.Fail();
    }
}
