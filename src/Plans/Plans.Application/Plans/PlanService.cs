using System.Text.Json;
using Plans.Contracts.Events;
using Plans.Contracts.Plans;
using Plans.Domain.Exceptions;
using Plans.Domain.Outbox;
using Plans.Domain.Plans;
using Plans.Domain.Tenants;

namespace Plans.Application.Plans;

public sealed class PlanService(
    IPlanRepository planRepository,
    ITenantRepository tenantRepository,
    IOutboxRepository outboxRepository)
{
    public async Task<PlanResponse> CreateAsync(CreatePlanRequest request, CancellationToken ct = default)
    {
        ValidateLimits(request.MonthlyQuota, request.RateLimitCapacity, request.RefillRatePerSecond);

        var ownerId = new TenantId(request.OwnerTenantId);
        _ = await tenantRepository.FindAsync(ownerId, ct)
            ?? throw new NotFoundException("Tenant", request.OwnerTenantId.ToString());

        var plan = new Plan(
            PlanId.New(),
            ownerId,
            request.Name,
            request.MonthlyQuota,
            request.RateLimitCapacity,
            request.RefillRatePerSecond);

        await planRepository.AddAsync(plan, ct);

        return ToResponse(plan);
    }

    public async Task<PlanResponse> GetAsync(Guid id, CancellationToken ct = default)
    {
        var plan = await planRepository.FindAsync(new PlanId(id), ct)
            ?? throw new NotFoundException("Plan", id.ToString());

        return ToResponse(plan);
    }

    public async Task<IReadOnlyList<PlanResponse>> ListAsync(Guid? ownerId, CancellationToken ct = default)
    {
        TenantId? ownerTenantId = ownerId.HasValue ? new TenantId(ownerId.Value) : null;
        var plans = await planRepository.ListAsync(ownerTenantId, ct);
        return plans.Select(ToResponse).ToList();
    }

    public async Task<PlanResponse> UpdateAsync(Guid id, UpdatePlanRequest request, CancellationToken ct = default)
    {
        ValidateLimits(request.MonthlyQuota, request.RateLimitCapacity, request.RefillRatePerSecond);

        var plan = await planRepository.FindAsync(new PlanId(id), ct)
            ?? throw new NotFoundException("Plan", id.ToString());

        plan.UpdateLimits(request.MonthlyQuota, request.RateLimitCapacity, request.RefillRatePerSecond);

        await AddPlanUpdatedOutboxEntryAsync(plan, ct);
        await planRepository.SaveChangesAsync(ct);

        return ToResponse(plan);
    }

    // A plan's limits changed: emit PlanUpdated on the outbox so Enforcement can evict the
    // cached resolutions tagged with this plan (#64). Partitioned by owner tenant to preserve
    // per-tenant ordering on the plans.changes topic. Saved in the same change set as the
    // limit update so the event never escapes without the write, or vice versa.
    private async Task AddPlanUpdatedOutboxEntryAsync(Plan plan, CancellationToken ct)
    {
        var evt = new PlanUpdatedEvent(
            plan.Id.Value,
            plan.OwnerTenantId.Value,
            plan.MonthlyQuota,
            plan.RateLimitCapacity,
            (double)plan.RefillRatePerSecond,
            DateTimeOffset.UtcNow);

        var entry = new OutboxEntry(
            Guid.NewGuid(),
            nameof(PlanUpdatedEvent),
            JsonSerializer.Serialize(evt),
            DateTimeOffset.UtcNow,
            plan.OwnerTenantId.Value.ToString());

        await outboxRepository.AddAsync(entry, ct);
    }

    private static void ValidateLimits(int monthlyQuota, int rateLimitCapacity, decimal refillRatePerSecond)
    {
        if (monthlyQuota <= 0)
            throw new DomainException("plan.invalid_quota", "MonthlyQuota must be greater than zero.");

        if (rateLimitCapacity <= 0)
            throw new DomainException("plan.invalid_capacity", "RateLimitCapacity must be greater than zero.");

        if (refillRatePerSecond <= 0)
            throw new DomainException("plan.invalid_refill_rate", "RefillRatePerSecond must be greater than zero.");
    }

    private static PlanResponse ToResponse(Plan p) =>
        new(p.Id.Value, p.OwnerTenantId.Value, p.Name, p.MonthlyQuota, p.RateLimitCapacity, p.RefillRatePerSecond);
}
