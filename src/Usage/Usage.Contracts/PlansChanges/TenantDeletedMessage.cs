namespace Usage.Contracts.PlansChanges;

/// <summary>Payload of a <c>TenantDeletedEvent</c> from Plans.</summary>
public sealed record TenantDeletedMessage(Guid TenantId, DateTimeOffset DeletedAt);
