using Enforcement.Domain.Quota;

namespace Enforcement.Application.Quota;

public interface IQuotaCounter
{
    Task<long> IncrementAsync(Guid tenantId, QuotaPeriod period, CancellationToken ct = default);
    Task DecrementAsync(Guid tenantId, QuotaPeriod period, CancellationToken ct = default);
}
