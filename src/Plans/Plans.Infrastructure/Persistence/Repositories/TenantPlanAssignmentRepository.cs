using Microsoft.EntityFrameworkCore;
using Plans.Domain.Plans;
using Plans.Domain.Tenants;

namespace Plans.Infrastructure.Persistence.Repositories;

internal sealed class TenantPlanAssignmentRepository(PlansDbContext db) : ITenantPlanAssignmentRepository
{
    public Task<TenantPlanAssignment?> GetCurrentAssignmentAsync(TenantId tenantId, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;

        return db.TenantPlanAssignments
            .FirstOrDefaultAsync(a =>
                a.TenantId == tenantId &&
                a.ValidFrom <= now &&
                (a.ValidUntil == null || a.ValidUntil > now), ct);
    }

    public async Task<IReadOnlyList<Plan>> GetSiblingCurrentPlansAsync(
        TenantId parentId,
        TenantId excludeTenantId,
        CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;

        return await (
            from child in db.Tenants
            where child.ParentId == parentId && child.Id != excludeTenantId
            join assignment in db.TenantPlanAssignments on child.Id equals assignment.TenantId
            where assignment.ValidFrom <= now && (assignment.ValidUntil == null || assignment.ValidUntil > now)
            join plan in db.Plans on assignment.PlanId equals plan.Id
            select plan
        ).ToListAsync(ct);
    }

    public async Task AddAsync(TenantPlanAssignment assignment, CancellationToken ct = default)
    {
        // Does not call SaveChangesAsync — caller must do so to atomically close
        // the previous assignment and persist the new one in one transaction.
        await db.TenantPlanAssignments.AddAsync(assignment, ct);
    }

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        db.SaveChangesAsync(ct);
}
