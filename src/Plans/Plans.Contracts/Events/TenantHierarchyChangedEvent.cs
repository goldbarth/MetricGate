namespace Plans.Contracts.Events;

public sealed record TenantHierarchyChangedEvent(
    Guid TenantId,
    Guid? OldParentTenantId,
    Guid? NewParentTenantId,
    DateTimeOffset ChangedAt)
{
    public string EventVersion { get; } = "1";
}
