using Plans.Domain.Tenants;

namespace Plans.Domain.Plans;

public sealed class Plan
{
    public PlanId Id { get; }
    public TenantId OwnerTenantId { get; private set; }
    public string Name { get; private set; }
    public int MonthlyQuota { get; private set; }
    public int RateLimitCapacity { get; private set; }
    public decimal RefillRatePerSecond { get; private set; }

    public Plan(
        PlanId id,
        TenantId ownerTenantId,
        string name,
        int monthlyQuota,
        int rateLimitCapacity,
        decimal refillRatePerSecond)
    {
        Id = id;
        OwnerTenantId = ownerTenantId;
        Name = name;
        MonthlyQuota = monthlyQuota;
        RateLimitCapacity = rateLimitCapacity;
        RefillRatePerSecond = refillRatePerSecond;
    }

    public void UpdateLimits(int monthlyQuota, int rateLimitCapacity, decimal refillRatePerSecond)
    {
        MonthlyQuota = monthlyQuota;
        RateLimitCapacity = rateLimitCapacity;
        RefillRatePerSecond = refillRatePerSecond;
    }
}
