namespace Plans.Contracts.Plans;

public sealed record AssignPlanResponse(
    Guid AssignmentId,
    Guid TenantId,
    Guid PlanId,
    DateTimeOffset ValidFrom,
    string? Warning = null);
