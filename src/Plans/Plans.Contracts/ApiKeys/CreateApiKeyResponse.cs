namespace Plans.Contracts.ApiKeys;

public sealed record CreateApiKeyResponse(
    Guid Id,
    string PlaintextKey,
    string[] Scopes,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt);
