namespace Plans.Domain.Plans;

public readonly record struct TenantPlanAssignmentId(Guid Value)
{
    public static TenantPlanAssignmentId New() => new(Guid.NewGuid());
}
