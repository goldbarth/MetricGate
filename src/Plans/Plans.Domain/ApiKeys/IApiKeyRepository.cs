using Plans.Domain.Tenants;

namespace Plans.Domain.ApiKeys;

public interface IApiKeyRepository
{
    Task<ApiKey?> FindByIdAsync(ApiKeyId id, CancellationToken ct = default);
    Task<ApiKey?> FindByKeyHashAsync(string keyHash, CancellationToken ct = default);
    Task<IReadOnlyList<ApiKey>> GetByTenantIdAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(ApiKey apiKey, CancellationToken ct = default);
    Task<IReadOnlyList<ApiKey>> FindExpiredGraceKeysAsync(DateTimeOffset now, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
