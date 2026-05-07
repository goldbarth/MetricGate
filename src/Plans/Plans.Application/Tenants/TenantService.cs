using Plans.Contracts.Tenants;
using Plans.Domain.Exceptions;
using Plans.Domain.Tenants;

namespace Plans.Application.Tenants;

public sealed class TenantService(
    ITenantRepository repository,
    TenantHierarchyService hierarchyService)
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

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var tenantId = new TenantId(id);

        var tenant = await repository.FindAsync(tenantId, ct)
            ?? throw new NotFoundException("Tenant", id.ToString());

        if (await repository.HasDescendantsAsync(tenantId, ct))
            throw new DomainException("tenant.has_descendants",
                "Cannot delete a tenant that has descendants.");

        await repository.DeleteAsync(tenantId, ct);
    }

    private static TenantResponse ToResponse(Tenant t) =>
        new(t.Id.Value, t.Name, t.Type.ToString(), t.ParentId?.Value, t.CreatedAt);
}
