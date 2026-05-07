using Plans.Domain.Events;

namespace Plans.Domain.Tenants;

public sealed class Tenant
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public TenantId Id { get; }
    public TenantId? ParentId { get; private set; }
    public TenantType Type { get; private set; }
    public string Name { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;

    public Tenant(TenantId id, TenantType type, string name, DateTimeOffset createdAt, TenantId? parentId = null)
    {
        Id = id;
        Type = type;
        Name = name;
        CreatedAt = createdAt;
        ParentId = parentId;
    }

    public void ChangeParent(TenantId newParentId)
    {
        var oldParentId = ParentId;
        ParentId = newParentId;

        _domainEvents.Add(new TenantHierarchyChangedEvent(Id, oldParentId, newParentId, DateTimeOffset.UtcNow));
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
