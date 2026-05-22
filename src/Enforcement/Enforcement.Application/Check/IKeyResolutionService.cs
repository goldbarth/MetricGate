using Enforcement.Domain.Check;

namespace Enforcement.Application.Check;

public interface IKeyResolutionService
{
    Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default);
}
