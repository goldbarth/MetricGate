using Plans.Domain.Tenants;

namespace Plans.Domain.Plans;

public interface IPlanRepository
{
    Task<Plan?> FindAsync(PlanId id, CancellationToken ct = default);

    Task<IReadOnlyList<Plan>> ListAsync(TenantId? ownerId, CancellationToken ct = default);

    Task AddAsync(Plan plan, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
