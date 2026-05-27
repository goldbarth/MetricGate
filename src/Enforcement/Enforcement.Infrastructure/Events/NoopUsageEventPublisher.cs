using Enforcement.Application.Events;
using Enforcement.Domain.Events;

namespace Enforcement.Infrastructure.Events;

public sealed class NoopUsageEventPublisher : IUsageEventPublisher
{
    public Task PublishAsync(UsageEvent usageEvent, CancellationToken ct = default) =>
        Task.CompletedTask;
}
