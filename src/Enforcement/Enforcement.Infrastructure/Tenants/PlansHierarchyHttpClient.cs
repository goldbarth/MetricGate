using Enforcement.Application.Tenants;
using Enforcement.Domain.Tenants;

namespace Enforcement.Infrastructure.Tenants;

public sealed class PlansHierarchyHttpClient : IPlansHierarchyClient
{
    public Task<TenantHierarchy?> GetAsync(Guid tenantId, CancellationToken ct = default)
        => Task.FromResult<TenantHierarchy?>(null);
}
