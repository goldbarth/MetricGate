using Plans.Domain.Plans;
using Plans.Domain.Tenants;

namespace Plans.Application.Resolution;

/// <summary>
/// The single definition of a tenant's <b>effective plan</b>: the plan of its own current assignment,
/// or <c>null</c> when the tenant has no active assignment. There is deliberately no inheritance up the
/// ancestor chain — an unassigned tenant has no effective plan, exactly as the Enforcement-facing
/// resolution sees it. Both the hot-path key resolution (<see cref="ApiKeyResolutionService"/>) and the
/// admin plan-inheritance view (#181) resolve through here, so the two paths can never drift on what
/// "effective plan" means.
/// </summary>
public sealed class TenantEffectivePlanResolver(
    ITenantPlanAssignmentRepository assignmentRepository,
    IPlanRepository planRepository)
{
    public async Task<Plan?> ResolveAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var assignment = await assignmentRepository.GetCurrentAssignmentAsync(tenantId, ct);
        if (assignment is null)
            return null;

        return await planRepository.FindAsync(assignment.PlanId, ct);
    }
}
