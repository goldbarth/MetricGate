namespace Enforcement.Contracts.Check;

public sealed record CheckResponse(
    string Decision,
    string? Reason,
    Guid? TenantId,
    PlanSummary? Plan,
    CounterState? Counters
);
