using Plans.Application.Resolution;
using Plans.Contracts.Plans;
using Plans.Domain.Tenants;

namespace Plans.Application.Plans;

/// <summary>
/// Produces the effective plan of every tenant in a subtree for the admin inheritance view (#181). Each
/// tenant resolves through the shared <see cref="TenantEffectivePlanResolver"/> (own current assignment,
/// no ancestor inheritance), so the view agrees with the Enforcement-facing resolution. The caller (the
/// BFF) presents the parent-ceiling relationship by joining these results on the tenant hierarchy.
/// </summary>
public sealed class EffectivePlanService(
    ITenantRepository tenantRepository,
    TenantEffectivePlanResolver resolver)
{
    public async Task<IReadOnlyList<EffectivePlanResponse>> GetSubtreeAsync(Guid rootId, CancellationToken ct = default)
    {
        var tenants = await tenantRepository.GetSubtreeAsync(new TenantId(rootId), ct);

        var result = new List<EffectivePlanResponse>(tenants.Count);
        foreach (var tenant in tenants)
        {
            var plan = await resolver.ResolveAsync(tenant.Id, ct);
            result.Add(new EffectivePlanResponse(
                tenant.Id.Value,
                plan is null
                    ? null
                    : new EffectivePlan(
                        plan.Id.Value,
                        plan.Name,
                        plan.MonthlyQuota,
                        plan.RateLimitCapacity,
                        plan.RefillRatePerSecond)));
        }

        return result;
    }
}
