namespace Enforcement.Application.Invalidation;

public interface IInvalidationHandler
{
    string EventType { get; }
    Task HandleAsync(string payload, CancellationToken ct = default);
}
