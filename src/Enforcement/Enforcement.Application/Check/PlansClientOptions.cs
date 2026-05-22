namespace Enforcement.Application.Check;

public sealed class PlansClientOptions
{
    public string BaseUrl { get; set; } = string.Empty;
    public string InternalJwtSecret { get; set; } = string.Empty;
    public int TimeoutMs { get; set; } = 200;
    public int RetryDelayMs { get; set; } = 50;
    public int CircuitBreakerThreshold { get; set; } = 5;
    public double CircuitBreakerBreakDurationSeconds { get; set; } = 30;
}
