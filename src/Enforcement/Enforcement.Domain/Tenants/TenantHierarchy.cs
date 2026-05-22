namespace Enforcement.Domain.Tenants;

public sealed record TenantHierarchy(
    Guid TenantId,
    IReadOnlyList<Guid> ParentChain,
    IReadOnlySet<Guid> Subtree
);
