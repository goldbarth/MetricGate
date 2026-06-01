namespace Usage.Contracts.PlansChanges;

/// <summary>Payload of a <c>TenantHierarchyChangedEvent</c> from Plans.</summary>
public sealed record TenantHierarchyChangedMessage(
    Guid TenantId,
    Guid? OldParentTenantId,
    Guid? NewParentTenantId,
    DateTimeOffset ChangedAt);
