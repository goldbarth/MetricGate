namespace Plans.Contracts.ApiKeys;

public sealed record RotateApiKeyResponse(
    Guid NewKeyId,
    string PlaintextKey,
    string[] Scopes,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset GraceExpiresAt);
