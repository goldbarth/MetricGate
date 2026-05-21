namespace Plans.Contracts.Events;

public sealed record ApiKeyRotatedEvent(
    Guid OldKeyId,
    Guid NewKeyId,
    Guid TenantId,
    DateTimeOffset RotatedAt,
    DateTimeOffset GraceExpiresAt)
{
    public string EventVersion { get; } = "1";
}
