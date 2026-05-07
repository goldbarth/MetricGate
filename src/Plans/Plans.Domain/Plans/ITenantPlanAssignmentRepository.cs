using Plans.Domain.Tenants;

namespace Plans.Domain.Plans;

public interface ITenantPlanAssignmentRepository
{
    /// <summary>
    /// Returns the active assignment (ValidFrom ≤ now, ValidUntil IS NULL or > now).
    /// Returns null when the tenant has no active plan.
    /// </summary>
    Task<TenantPlanAssignment?> GetCurrentAssignmentAsync(TenantId tenantId, CancellationToken ct = default);

    /// <summary>
    /// Returns the current plans for all children of <paramref name="parentId"/>,
    /// excluding the tenant identified by <paramref name="excludeTenantId"/>.
    /// Used for aggregate overbooking calculation.
    /// </summary>
    Task<IReadOnlyList<Plan>> GetSiblingCurrentPlansAsync(
        TenantId parentId,
        TenantId excludeTenantId,
        CancellationToken ct = default);

    Task AddAsync(TenantPlanAssignment assignment, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
