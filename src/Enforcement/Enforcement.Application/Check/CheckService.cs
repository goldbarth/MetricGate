using System.Security.Cryptography;
using System.Text;
using Enforcement.Domain.Check;

namespace Enforcement.Application.Check;

public sealed class CheckService(IKeyResolutionService resolver)
{
    public async Task<CheckResult> CheckAsync(string apiKey, CancellationToken ct = default)
    {
        var hash = ComputeHash(apiKey);
        var resolution = await resolver.ResolveAsync(hash, ct);

        if (resolution is null)
            return CheckResult.Denied(DenyReason.UnknownKey);

        if (resolution.IsRevoked)
            return CheckResult.Denied(DenyReason.RevokedKey);

        return CheckResult.Allowed(resolution);
    }

    private static string ComputeHash(string apiKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(apiKey));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
