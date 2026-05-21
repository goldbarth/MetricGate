using Microsoft.EntityFrameworkCore;
using Plans.Domain.ApiKeys;
using Plans.Domain.Tenants;

namespace Plans.Infrastructure.Persistence.Repositories;

internal sealed class ApiKeyRepository(PlansDbContext db) : IApiKeyRepository
{
    public Task<ApiKey?> FindByIdAsync(ApiKeyId id, CancellationToken ct = default) =>
        db.ApiKeys.FirstOrDefaultAsync(k => k.Id == id, ct);

    public Task<ApiKey?> FindByKeyHashAsync(string keyHash, CancellationToken ct = default) =>
        db.ApiKeys.FirstOrDefaultAsync(k => k.KeyHash == keyHash, ct);

    public async Task<IReadOnlyList<ApiKey>> GetByTenantIdAsync(TenantId tenantId, CancellationToken ct = default) =>
        await db.ApiKeys.Where(k => k.TenantId == tenantId).ToListAsync(ct);

    public Task AddAsync(ApiKey apiKey, CancellationToken ct = default) =>
        db.ApiKeys.AddAsync(apiKey, ct).AsTask();

    public async Task<IReadOnlyList<ApiKey>> FindExpiredGraceKeysAsync(DateTimeOffset now, CancellationToken ct = default) =>
        await db.ApiKeys
            .Where(k => k.SupersededBy != null && k.GraceExpiresAt != null && k.GraceExpiresAt < now && k.RevokedAt == null)
            .ToListAsync(ct);

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        db.SaveChangesAsync(ct);
}
