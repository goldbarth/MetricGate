using Usage.Contracts.Events;

namespace Usage.Application.Events;

/// <summary>
/// Handles a single usage event consumed from <c>usage.events</c>.
/// The consumer commits the Kafka offset only after this method returns
/// successfully, so an implementation must complete its persistence (or other
/// side effects) before returning.
/// </summary>
public interface IUsageEventHandler
{
    Task HandleAsync(UsageEventMessage message, CancellationToken ct = default);
}
