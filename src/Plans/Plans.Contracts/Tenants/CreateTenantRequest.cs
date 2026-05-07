namespace Plans.Contracts.Tenants;

public sealed record CreateTenantRequest(
    string Name,
    string Type,
    Guid? ParentId);
