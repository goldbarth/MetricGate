using Microsoft.Extensions.Logging;
using Plans.Contracts.Plans;
using Plans.Domain.Events;
using Plans.Domain.Exceptions;
using Plans.Domain.Plans;
using Plans.Domain.Tenants;

namespace Plans.Application.Plans;

public sealed class PlanAssignmentService(
    ITenantRepository tenantRepository,
    IPlanRepository planRepository,
    ITenantPlanAssignmentRepository assignmentRepository,
    ILogger<PlanAssignmentService> logger)
{
    public async Task<AssignPlanResponse> AssignAsync(
        Guid tenantId,
        AssignPlanRequest request,
        CancellationToken ct = default)
    {
        var tenantTenantId = new TenantId(tenantId);
        var planId = new PlanId(request.PlanId);

        var tenant = await tenantRepository.FindAsync(tenantTenantId, ct)
            ?? throw new NotFoundException("Tenant", tenantId.ToString());

        var plan = await planRepository.FindAsync(planId, ct)
            ?? throw new NotFoundException("Plan", request.PlanId.ToString());

        // Load tenant's current assignment now — needed for closing atomically later.
        var currentAssignment = await assignmentRepository.GetCurrentAssignmentAsync(tenantTenantId, ct);

        string? warning = null;

        if (tenant.ParentId.HasValue)
            warning = await ValidateAgainstParentAsync(tenant, plan, ct);

        var now = DateTimeOffset.UtcNow;
        currentAssignment?.Close(now);

        var newAssignment = new TenantPlanAssignment(
            TenantPlanAssignmentId.New(), tenantTenantId, planId, now);

        await assignmentRepository.AddAsync(newAssignment, ct);
        await assignmentRepository.SaveChangesAsync(ct);

        return new AssignPlanResponse(newAssignment.Id.Value, tenantId, request.PlanId, now, warning);
    }

    private async Task<string?> ValidateAgainstParentAsync(Tenant tenant, Plan plan, CancellationToken ct)
    {
        var parentAssignment = await assignmentRepository.GetCurrentAssignmentAsync(tenant.ParentId!.Value, ct);
        if (parentAssignment is null)
            return null;

        var parentPlan = await planRepository.FindAsync(parentAssignment.PlanId, ct);
        if (parentPlan is null)
            return null;

        EnforceCeiling(plan, parentPlan);

        return await CheckAggregateAsync(tenant, plan, parentPlan, ct);
    }

    private static void EnforceCeiling(Plan plan, Plan parentPlan)
    {
        if (plan.MonthlyQuota > parentPlan.MonthlyQuota ||
            plan.RateLimitCapacity > parentPlan.RateLimitCapacity ||
            plan.RefillRatePerSecond > parentPlan.RefillRatePerSecond)
        {
            throw new DomainException("plan.exceeds_parent_limit",
                "Plan limits exceed the parent tenant's plan limits.");
        }
    }

    private async Task<string?> CheckAggregateAsync(
        Tenant tenant,
        Plan plan,
        Plan parentPlan,
        CancellationToken ct)
    {
        var siblingPlans = await assignmentRepository.GetSiblingCurrentPlansAsync(
            tenant.ParentId!.Value, tenant.Id, ct);

        var exceeds =
            siblingPlans.Sum(p => p.MonthlyQuota) + plan.MonthlyQuota > parentPlan.MonthlyQuota ||
            siblingPlans.Sum(p => p.RateLimitCapacity) + plan.RateLimitCapacity > parentPlan.RateLimitCapacity ||
            siblingPlans.Sum(p => p.RefillRatePerSecond) + plan.RefillRatePerSecond > parentPlan.RefillRatePerSecond;

        if (!exceeds)
            return null;

        logger.LogInformation(
            "AggregateLimitExceeded: ParentTenantId={ParentId} AssignedTenantId={TenantId} PlanId={PlanId}",
            tenant.ParentId!.Value.Value, tenant.Id.Value, plan.Id.Value);

        return "Aggregate sibling plan limits exceed the parent plan limits. Assignment succeeded with overbooking.";
    }
}
