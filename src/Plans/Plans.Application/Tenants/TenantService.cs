using System.Text.Json;
using Plans.Contracts.Events;
using Plans.Contracts.Tenants;
using Plans.Domain.Exceptions;
using Plans.Domain.Outbox;
using Plans.Domain.Tenants;

namespace Plans.Application.Tenants;

public sealed class TenantService(
    ITenantRepository repository,
    TenantHierarchyService hierarchyService,
    IOutboxRepository outboxRepository)
{
    public async Task<TenantResponse> CreateAsync(CreateTenantRequest request, CancellationToken ct = default)
    {
        if (!Enum.TryParse<TenantType>(request.Type, ignoreCase: true, out var tenantType))
            throw new DomainException("tenant.invalid_type", $"Unknown tenant type '{request.Type}'.");

        TenantId? parentId = null;
        TenantType parentType = default;

        if (request.ParentId.HasValue)
        {
            parentId = new TenantId(request.ParentId.Value);
            var parent = await repository.FindAsync(parentId.Value, ct)
                ?? throw new NotFoundException("Tenant", request.ParentId.Value.ToString());

            parentType = parent.Type;
        }
        else if (tenantType != TenantType.Root)
        {
            throw new DomainException("tenant.parent_required",
                "Only Root tenants can be created without a parent.");
        }

        var newId = TenantId.New();

        if (parentId.HasValue)
            await hierarchyService.ValidateParentAssignmentAsync(newId, tenantType, parentId.Value, parentType, ct);

        var tenant = new Tenant(newId, tenantType, request.Name, DateTimeOffset.UtcNow, parentId);

        // Track the outbox entry first so AddAsync's SaveChanges commits the tenant
        // and the event in a single transaction (transactional outbox).
        await outboxRepository.AddAsync(BuildCreatedEntry(tenant), ct);
        await repository.AddAsync(tenant, ct);

        return ToResponse(tenant);
    }

    public async Task<TenantResponse> GetAsync(Guid id, CancellationToken ct = default)
    {
        var tenant = await repository.FindAsync(new TenantId(id), ct)
            ?? throw new NotFoundException("Tenant", id.ToString());

        return ToResponse(tenant);
    }

    public async Task<IReadOnlyList<TenantResponse>> ListAsync(Guid? parentId, CancellationToken ct = default)
    {
        TenantId? parentTenantId = parentId.HasValue ? new TenantId(parentId.Value) : null;
        var tenants = await repository.ListAsync(parentTenantId, ct);
        return tenants.Select(ToResponse).ToList();
    }

    public async Task<IReadOnlyList<TenantResponse>> GetSubtreeAsync(Guid rootId, CancellationToken ct = default)
    {
        var tenants = await repository.GetSubtreeAsync(new TenantId(rootId), ct);
        return tenants.Select(ToResponse).ToList();
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var tenantId = new TenantId(id);

        var tenant = await repository.FindAsync(tenantId, ct)
            ?? throw new NotFoundException("Tenant", id.ToString());

        if (await repository.HasDescendantsAsync(tenantId, ct))
            throw new DomainException("tenant.has_descendants",
                "Cannot delete a tenant that has descendants.");

        // Track the outbox entry first; DeleteAsync removes the tenant and saves both
        // in one transaction.
        await outboxRepository.AddAsync(BuildDeletedEntry(tenantId), ct);
        await repository.DeleteAsync(tenantId, ct);
    }

    private static OutboxEntry BuildCreatedEntry(Tenant tenant)
    {
        var evt = new TenantCreatedEvent(
            tenant.Id.Value,
            tenant.ParentId?.Value,
            tenant.Type.ToString(),
            tenant.Name,
            tenant.CreatedAt);

        return new OutboxEntry(
            Guid.NewGuid(),
            nameof(TenantCreatedEvent),
            JsonSerializer.Serialize(evt),
            DateTimeOffset.UtcNow,
            tenant.Id.Value.ToString());
    }

    private static OutboxEntry BuildDeletedEntry(TenantId tenantId)
    {
        var now = DateTimeOffset.UtcNow;
        var evt = new TenantDeletedEvent(tenantId.Value, now);

        return new OutboxEntry(
            Guid.NewGuid(),
            nameof(TenantDeletedEvent),
            JsonSerializer.Serialize(evt),
            now,
            tenantId.Value.ToString());
    }

    private static TenantResponse ToResponse(Tenant t) =>
        new(t.Id.Value, t.Name, t.Type.ToString(), t.ParentId?.Value, t.CreatedAt);
}
