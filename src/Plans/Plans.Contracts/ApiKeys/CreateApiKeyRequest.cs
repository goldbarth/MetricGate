namespace Plans.Contracts.ApiKeys;

public sealed record CreateApiKeyRequest(string[]? Scopes, DateTimeOffset? ExpiresAt);
