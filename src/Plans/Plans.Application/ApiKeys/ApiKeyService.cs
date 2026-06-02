using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Plans.Contracts.ApiKeys;
using Plans.Contracts.Events;
using Plans.Domain.ApiKeys;
using Plans.Domain.Exceptions;
using Plans.Domain.Outbox;
using Plans.Domain.Tenants;

namespace Plans.Application.ApiKeys;

public sealed class ApiKeyService(
    IApiKeyRepository apiKeyRepository,
    ITenantRepository tenantRepository,
    IOutboxRepository outboxRepository,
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

    public async Task RevokeAsync(ApiKeyId keyId, CancellationToken ct = default)
    {
        var key = await apiKeyRepository.FindByIdAsync(keyId, ct)
            ?? throw new NotFoundException("ApiKey", keyId.Value.ToString());

        var now = DateTimeOffset.UtcNow;

        key.Revoke(now);
        await AddRevokedOutboxEntryAsync(key, now, ct);

        if (key.SupersededBy is { } successorId)
        {
            var successor = await apiKeyRepository.FindByIdAsync(successorId, ct);
            if (successor is not null)
            {
                successor.Revoke(now);
                await AddRevokedOutboxEntryAsync(successor, now, ct);
            }
        }

        await apiKeyRepository.SaveChangesAsync(ct);
    }

    private async Task AddRevokedOutboxEntryAsync(ApiKey key, DateTimeOffset now, CancellationToken ct)
    {
        var evt = new ApiKeyRevokedEvent(key.Id.Value, key.TenantId.Value, key.KeyHash, now);
        var payload = JsonSerializer.Serialize(evt);
        var entry = new OutboxEntry(Guid.NewGuid(), nameof(ApiKeyRevokedEvent), payload, now, key.TenantId.Value.ToString());
        await outboxRepository.AddAsync(entry, ct);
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
