using Enforcement.Domain.Tenants;

namespace Enforcement.Application.Tenants;

public interface ITenantHierarchyCache
{
    Task<TenantHierarchy?> GetAsync(Guid tenantId, CancellationToken ct = default);
}
