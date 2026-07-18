namespace Enforcement.Domain.Check;

public sealed record CheckResult
{
    public bool IsAllowed { get; init; }
    public string? Reason { get; init; }
    public KeyResolution? Resolution { get; init; }
    public CounterState? Counters { get; init; }

    public static CheckResult Allowed(KeyResolution resolution, CounterState counters) =>
        new() { IsAllowed = true, Resolution = resolution, Counters = counters };

    public static CheckResult Denied(string reason) =>
        new() { IsAllowed = false, Reason = reason };
}
