namespace Enforcement.Domain.Check;

public sealed record CheckResult
{
    public bool IsAllowed { get; init; }
    public string? Reason { get; init; }
    public KeyResolution? Resolution { get; init; }

    public static CheckResult Allowed(KeyResolution resolution) =>
        new() { IsAllowed = true, Resolution = resolution };

    public static CheckResult Denied(string reason) =>
        new() { IsAllowed = false, Reason = reason };
}
