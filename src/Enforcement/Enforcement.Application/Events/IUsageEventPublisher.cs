using Enforcement.Domain.Events;

namespace Enforcement.Application.Events;

public interface IUsageEventPublisher
{
    Task PublishAsync(UsageEvent usageEvent, CancellationToken ct = default);
}
