using Plans.Domain.Tenants;

namespace Plans.Domain.Plans;

public sealed class TenantPlanAssignment
{
    public TenantPlanAssignmentId Id { get; }
    public TenantId TenantId { get; private set; }
    public PlanId PlanId { get; private set; }
    public DateTimeOffset ValidFrom { get; private set; }
    public DateTimeOffset? ValidUntil { get; private set; }

    public TenantPlanAssignment(
        TenantPlanAssignmentId id,
        TenantId tenantId,
        PlanId planId,
        DateTimeOffset validFrom,
        DateTimeOffset? validUntil = null)
    {
        Id = id;
        TenantId = tenantId;
        PlanId = planId;
        ValidFrom = validFrom;
        ValidUntil = validUntil;
    }

    public void Close(DateTimeOffset closedAt) => ValidUntil = closedAt;
}
