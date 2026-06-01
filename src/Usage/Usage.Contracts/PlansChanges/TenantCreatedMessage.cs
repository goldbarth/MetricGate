namespace Usage.Contracts.PlansChanges;

/// <summary>Payload of a <c>TenantCreatedEvent</c> from Plans.</summary>
public sealed record TenantCreatedMessage(
    Guid TenantId,
    Guid? ParentTenantId,
    string TenantType,
    string Name,
    DateTimeOffset CreatedAt);
