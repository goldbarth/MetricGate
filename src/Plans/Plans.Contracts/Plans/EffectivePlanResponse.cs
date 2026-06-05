namespace Plans.Contracts.Plans;

/// <summary>
/// A tenant's effective plan for the admin inheritance view (#181): the plan of the tenant's own
/// current assignment, or <c>null</c> when it has none. There is no inheritance up the ancestor chain —
/// <c>null</c> means "no effective plan", exactly as the Enforcement-facing resolution sees it. The
/// parent-ceiling relationship is derived client-side by joining on the tenant hierarchy.
/// </summary>
public sealed record EffectivePlanResponse(Guid TenantId, EffectivePlan? Plan);

/// <summary>The limits of a tenant's effective plan.</summary>
public sealed record EffectivePlan(
    Guid PlanId,
    string Name,
    int MonthlyQuota,
    int RateLimitCapacity,
    decimal RefillRatePerSecond);
