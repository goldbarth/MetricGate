using Microsoft.EntityFrameworkCore;
using Plans.Domain.Plans;
using Plans.Domain.Tenants;

namespace Plans.Infrastructure.Persistence.Repositories;

internal sealed class PlanRepository(PlansDbContext db) : IPlanRepository
{
    public Task<Plan?> FindAsync(PlanId id, CancellationToken ct = default) =>
        db.Plans.FindAsync([id], ct).AsTask();

    public async Task<IReadOnlyList<Plan>> ListAsync(TenantId? ownerId, CancellationToken ct = default)
    {
        var query = db.Plans.AsQueryable();

        if (ownerId.HasValue)
            query = query.Where(p => p.OwnerTenantId == ownerId);

        return await query.OrderBy(p => p.Name).ToListAsync(ct);
    }

    public async Task AddAsync(Plan plan, CancellationToken ct = default)
    {
        await db.Plans.AddAsync(plan, ct);
        await db.SaveChangesAsync(ct);
    }

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        db.SaveChangesAsync(ct);
}
