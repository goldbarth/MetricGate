using Enforcement.Domain.Tenants;

namespace Enforcement.Application.Tenants;

public interface IPlansHierarchyClient
{
    Task<TenantHierarchy?> GetAsync(Guid tenantId, CancellationToken ct = default);
}
