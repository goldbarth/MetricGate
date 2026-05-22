using Enforcement.Domain.Check;

namespace Enforcement.Application.Check;

public interface IPlansClient
{
    Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default);
}
