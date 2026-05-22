using Enforcement.Application.Check;
using Enforcement.Domain.Check;

namespace Enforcement.Infrastructure.Check;

public sealed class KeyResolutionService : IKeyResolutionService
{
    public Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default)
        => Task.FromResult<KeyResolution?>(null);
}
