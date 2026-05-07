namespace Plans.Domain.Plans;

public readonly record struct PlanId(Guid Value)
{
    public static PlanId New() => new(Guid.NewGuid());
}
