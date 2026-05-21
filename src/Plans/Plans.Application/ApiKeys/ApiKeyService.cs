using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Plans.Contracts.ApiKeys;
using Plans.Domain.ApiKeys;
using Plans.Domain.Exceptions;
using Plans.Domain.Tenants;

namespace Plans.Application.ApiKeys;

public sealed class ApiKeyService(
    IApiKeyRepository apiKeyRepository,
    ITenantRepository tenantRepository,
    IOptions<KeyRotationOptions> rotationOptions)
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
        var keyHash = ComputeHash(plaintext);
        var scopes = request.Scopes is { Length: > 0 } s ? s : DefaultScopes;
        var now = DateTimeOffset.UtcNow;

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

    public async Task<RotateApiKeyResponse> RotateAsync(
        ApiKeyId keyId,
        CancellationToken ct = default)
    {
        var oldKey = await apiKeyRepository.FindByIdAsync(keyId, ct)
            ?? throw new NotFoundException("ApiKey", keyId.Value.ToString());

        var plaintext = GeneratePlaintextKey();
        var keyHash = ComputeHash(plaintext);
        var now = DateTimeOffset.UtcNow;
        var gracePeriod = rotationOptions.Value.GracePeriod;

        var newKey = new ApiKey(
            ApiKeyId.New(),
            oldKey.TenantId,
            keyHash,
            oldKey.Scopes,
            now,
            oldKey.ExpiresAt);

        oldKey.Rotate(newKey.Id, now, gracePeriod);

        await apiKeyRepository.AddAsync(newKey, ct);
        await apiKeyRepository.SaveChangesAsync(ct);

        return new RotateApiKeyResponse(
            newKey.Id.Value,
            plaintext,
            newKey.Scopes,
            newKey.CreatedAt,
            newKey.ExpiresAt,
            oldKey.GraceExpiresAt!.Value);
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
