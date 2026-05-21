namespace Plans.Contracts.Events;

public sealed record TenantDeletedEvent(Guid TenantId, DateTimeOffset DeletedAt)
{
    public string EventVersion { get; } = "1";
}
