namespace Plans.Contracts.Events;

public sealed record ApiKeyRevokedEvent(Guid KeyId, Guid TenantId, DateTimeOffset RevokedAt)
{
    public string EventVersion { get; } = "1";
}
