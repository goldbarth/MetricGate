namespace Plans.Contracts.ApiKeys;

public sealed record ApiKeyRevokedEvent(Guid KeyId, Guid TenantId, DateTimeOffset RevokedAt);
