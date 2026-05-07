using Microsoft.Extensions.Logging;
using Plans.Contracts.Tenants;
using Plans.Domain.Events;
using Plans.Domain.Exceptions;
using Plans.Domain.Tenants;

namespace Plans.Application.Tenants;

public sealed class TenantMoveService(
    ITenantRepository repository,
    TenantHierarchyService hierarchyService,
    ILogger<TenantMoveService> logger)
{
    public async Task MoveAsync(Guid tenantId, MoveTenantRequest request, CancellationToken ct = default)
    {
        var id = new TenantId(tenantId);
        var newParentId = new TenantId(request.NewParentId);

        // Acquire row-level lock before validation to serialize concurrent move attempts.
        var tenant = await repository.FindAndLockForUpdateAsync(id, ct)
            ?? throw new NotFoundException("Tenant", tenantId.ToString());

        var newParent = await repository.FindAsync(newParentId, ct)
            ?? throw new NotFoundException("Tenant", request.NewParentId.ToString());

        await hierarchyService.ValidateParentAssignmentAsync(
            id, tenant.Type,
            newParentId, newParent.Type,
            ct);

        tenant.ChangeParent(newParentId);

        await repository.CommitMoveAsync(ct);

        DispatchEvents(tenant);
    }

    private void DispatchEvents(Tenant tenant)
    {
        foreach (var domainEvent in tenant.DomainEvents)
        {
            if (domainEvent is TenantHierarchyChangedEvent e)
            {
                logger.LogInformation(
                    "TenantHierarchyChanged: TenantId={TenantId} OldParent={OldParentId} NewParent={NewParentId}",
                    e.TenantId.Value, e.OldParentId?.Value, e.NewParentId?.Value);
            }
        }

        tenant.ClearDomainEvents();
    }
}
