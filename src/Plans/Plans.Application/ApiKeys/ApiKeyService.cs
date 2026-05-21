using System.Security.Cryptography;
using System.Text;
using Plans.Contracts.ApiKeys;
using Plans.Domain.ApiKeys;
using Plans.Domain.Exceptions;
using Plans.Domain.Tenants;

namespace Plans.Application.ApiKeys;

public sealed class ApiKeyService(IApiKeyRepository apiKeyRepository, ITenantRepository tenantRepository)
{
    private static readonly string[] DefaultScopes = ["check"];

    public async Task<CreateApiKeyResponse> CreateAsync(
        TenantId tenantId,
        CreateApiKeyRequest request,
        CancellationToken ct = default)
    {
        _ = await tenantRepository.FindAsync(tenantId, ct)
            ?? throw new NotFoundException("Tenant", tenantId.Value.ToString());

        var plaintext = GeneratePlaintextKey();
        var keyHash   = ComputeHash(plaintext);
        var scopes    = request.Scopes is { Length: > 0 } s ? s : DefaultScopes;
        var now       = DateTimeOffset.UtcNow;

        var apiKey = new ApiKey(
            ApiKeyId.New(),
            tenantId,
            keyHash,
            scopes,
            now,
            request.ExpiresAt);

        await apiKeyRepository.AddAsync(apiKey, ct);
        await apiKeyRepository.SaveChangesAsync(ct);

        return new CreateApiKeyResponse(apiKey.Id.Value, plaintext, scopes, now, request.ExpiresAt);
    }

    private static string GeneratePlaintextKey()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToHexStringLower(bytes);
    }

    private static string ComputeHash(string plaintext)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(plaintext));
        return Convert.ToHexStringLower(hash);
    }
}
