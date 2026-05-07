using Plans.Domain.Tenants;

namespace Plans.Domain.Events;

public sealed record TenantHierarchyChangedEvent(
    TenantId TenantId,
    TenantId? OldParentId,
    TenantId? NewParentId,
    DateTimeOffset OccurredAt) : IDomainEvent;
