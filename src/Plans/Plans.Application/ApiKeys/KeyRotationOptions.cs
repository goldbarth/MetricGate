namespace Plans.Application.ApiKeys;

public sealed class KeyRotationOptions
{
    public TimeSpan GracePeriod { get; init; } = TimeSpan.FromHours(24);
}
