namespace Plans.Contracts.Tenants;

public sealed record TenantResponse(
    Guid Id,
    string Name,
    string Type,
    Guid? ParentId,
    DateTimeOffset CreatedAt);
