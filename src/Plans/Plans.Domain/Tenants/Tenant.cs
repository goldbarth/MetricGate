namespace Plans.Domain.Tenants;

public sealed class Tenant
{
    public TenantId Id { get; }
    public TenantId? ParentId { get; private set; }
    public TenantType Type { get; private set; }
    public string Name { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    
    public Tenant(TenantId id, TenantType type, string name, DateTimeOffset createdAt, TenantId? parentId = null)
    {
        Id = id;
        Type = type;
        Name = name;
        CreatedAt = createdAt;
        ParentId = parentId;
    }
}