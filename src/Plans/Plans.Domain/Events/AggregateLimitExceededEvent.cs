using Plans.Domain.Plans;
using Plans.Domain.Tenants;

namespace Plans.Domain.Events;

public sealed record AggregateLimitExceededEvent(
    TenantId ParentTenantId,
    TenantId AssignedTenantId,
    PlanId AssignedPlanId,
    DateTimeOffset OccurredAt) : IDomainEvent;
