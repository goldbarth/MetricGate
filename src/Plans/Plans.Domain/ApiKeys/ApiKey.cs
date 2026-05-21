using Plans.Domain.Exceptions;
using Plans.Domain.Tenants;

namespace Plans.Domain.ApiKeys;

public sealed class ApiKey
{
    public ApiKeyId Id { get; }
    public TenantId TenantId { get; private set; }
    public string KeyHash { get; private set; }
    public string[] Scopes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public ApiKeyId? SupersededBy { get; private set; }
    public DateTimeOffset? GraceExpiresAt { get; private set; }

    public ApiKey(
        ApiKeyId id,
        TenantId tenantId,
        string keyHash,
        string[] scopes,
        DateTimeOffset createdAt,
        DateTimeOffset? expiresAt = null)
    {
        Id = id;
        TenantId = tenantId;
        KeyHash = keyHash;
        Scopes = scopes;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public bool IsActive(DateTimeOffset now) =>
        RevokedAt is null &&
        (ExpiresAt is null || ExpiresAt > now) &&
        (GraceExpiresAt is null || GraceExpiresAt > now);

    public void Rotate(ApiKeyId successorId, DateTimeOffset now, TimeSpan gracePeriod)
    {
        if (RevokedAt is not null)
            throw new DomainException("api_key.already_revoked");
        if (SupersededBy is not null)
            throw new DomainException("api_key.already_rotated");

        SupersededBy = successorId;
        GraceExpiresAt = now + gracePeriod;
    }

    public void Revoke(DateTimeOffset revokedAt)
    {
        if (RevokedAt is not null) return;
        RevokedAt = revokedAt;
    }
}
