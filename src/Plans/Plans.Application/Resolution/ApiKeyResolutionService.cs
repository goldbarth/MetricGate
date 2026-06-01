using Plans.Contracts.Resolution;
using Plans.Domain.ApiKeys;
using Plans.Domain.Plans;

namespace Plans.Application.Resolution;

/// <summary>
/// Resolves an API key hash to its tenant, effective plan limits, and revocation
/// status for the Enforcement service's cache-miss path. Returns null when the key
/// is unknown or the tenant has no active plan, which the endpoint surfaces as 404.
/// </summary>
public sealed class ApiKeyResolutionService(
    IApiKeyRepository apiKeyRepository,
    ITenantPlanAssignmentRepository assignmentRepository,
    IPlanRepository planRepository)
{
    public async Task<KeyResolutionResponse?> ResolveAsync(string keyHash, CancellationToken ct = default)
    {
        var apiKey = await apiKeyRepository.FindByKeyHashAsync(keyHash, ct);
        if (apiKey is null)
            return null;

        var assignment = await assignmentRepository.GetCurrentAssignmentAsync(apiKey.TenantId, ct);
        if (assignment is null)
            return null;

        var plan = await planRepository.FindAsync(assignment.PlanId, ct);
        if (plan is null)
            return null;

        return new KeyResolutionResponse(
            ApiKeyId: apiKey.Id.Value,
            TenantId: apiKey.TenantId.Value,
            PlanId: plan.Id.Value,
            PlanName: plan.Name,
            MonthlyQuota: plan.MonthlyQuota,
            RateLimitCapacity: plan.RateLimitCapacity,
            RefillRatePerSecond: plan.RefillRatePerSecond,
            IsRevoked: !apiKey.IsActive(DateTimeOffset.UtcNow));
    }
}
