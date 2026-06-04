using System.Security.Claims;
using Bff.Plans;
using Microsoft.Extensions.Logging;

namespace Bff.Auth;

/// <summary>
/// The single enforcement point for user authorization on admin operations (ADR-012, #176a). Before
/// the BFF forwards any mutating admin action to Plans, a route calls
/// <see cref="IsAuthorizedAsync"/>: it applies the role gate and the shared subtree-containment rule
/// against the logged-in user's session. A failed check returns false and the route responds 403 —
/// no Plans call for the action is made. Plans then trusts the BFF as a service caller (pure Internal
/// JWT, no user claims). This is the only place admin authorization is enforced, so it is hardened and
/// tested to the V1 Plans-handler standard (#15).
/// </summary>
public sealed class AdminAuthorizationService(
    SubtreeResolver subtreeResolver,
    ILogger<AdminAuthorizationService> logger)
{
    // The logged-in admin's own tenant, minted by Keycloak — the same claim Plans uses for its V1
    // subtree check (Plans.Api.Auth.Claims.TenantId).
    public const string TenantIdClaim = "tenant_id";

    /// <summary>
    /// True if <paramref name="user"/> holds one of <paramref name="allowedRoles"/> and — for actions
    /// targeting a specific tenant — that target lies within the caller's subtree. <c>root-admin</c>
    /// bypasses the subtree check. The role gate runs first, so an insufficient role is rejected
    /// before any Plans call is made.
    /// </summary>
    public async Task<bool> IsAuthorizedAsync(
        ClaimsPrincipal user,
        IReadOnlyCollection<string> allowedRoles,
        Guid? targetTenantId,
        CancellationToken ct = default)
    {
        // Role gate first — no Plans call on a role failure.
        if (!allowedRoles.Any(user.IsInRole))
        {
            logger.LogWarning("Admin action denied: caller lacks any of the required roles.");
            return false;
        }

        // Root admin spans the whole hierarchy; no subtree containment applies.
        if (user.IsInRole(Roles.RootAdmin))
            return true;

        // Role-only action with no specific target resource: the role gate is the whole check.
        if (targetTenantId is not { } target)
            return true;

        if (!Guid.TryParse(user.FindFirstValue(TenantIdClaim), out var callerTenantId))
        {
            logger.LogWarning("Admin action denied: session carries no {Claim} claim.", TenantIdClaim);
            return false;
        }

        var hierarchy = await subtreeResolver.GetSubtreeAsync(callerTenantId, ct);

        if (SubtreeContainment.Contains(hierarchy, callerTenantId, target))
            return true;

        logger.LogWarning(
            "Admin action denied: caller tenant {Caller} targeted {Target} outside its subtree.",
            callerTenantId, target);
        return false;
    }
}
