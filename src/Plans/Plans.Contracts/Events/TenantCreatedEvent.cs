namespace Plans.Contracts.Events;

public sealed record TenantCreatedEvent(
    Guid TenantId,
    Guid? ParentTenantId,
    string TenantType,
    string Name,
    DateTimeOffset CreatedAt)
{
    public string EventVersion { get; } = "1";
}
