namespace Plans.Contracts.Events;

public sealed record ApiKeyRevokedEvent(Guid KeyId, Guid TenantId, string KeyHash, DateTimeOffset RevokedAt)
{
    public string EventVersion { get; } = "1";
}
