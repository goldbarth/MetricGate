using Microsoft.Extensions.Diagnostics.HealthChecks;
using Shouldly;
using Usage.Api.Health;
using Usage.Infrastructure.Messaging;

namespace Tests.Usage.Unit.Health;

/// <summary>
/// Covers the #54 acceptance criterion "stale Kafka consumer reported as Degraded": the
/// check is Healthy while the consumer's poll loop beats within the threshold and Degraded
/// once the beat goes stale (a stuck/dead consume thread).
/// </summary>
public sealed class KafkaConsumerHealthCheckTests
{
    private static readonly TimeSpan Threshold = TimeSpan.FromSeconds(30);

    private static Task<HealthCheckResult> CheckAsync(ConsumerHeartbeat heartbeat) =>
        new KafkaConsumerHealthCheck(heartbeat, Threshold)
            .CheckHealthAsync(new HealthCheckContext());

    // ── Healthy: recent beat ──

    [Fact]
    public async Task Healthy_WhenLastBeatWithinThreshold()
    {
        var heartbeat = new ConsumerHeartbeat(DateTimeOffset.UtcNow.AddSeconds(-5));

        var result = await CheckAsync(heartbeat);

        result.Status.ShouldBe(HealthStatus.Healthy);
    }

    [Fact]
    public async Task Healthy_AfterBeatRefreshesAStaleHeartbeat()
    {
        var heartbeat = new ConsumerHeartbeat(DateTimeOffset.UtcNow.AddMinutes(-10));

        heartbeat.Beat();

        (await CheckAsync(heartbeat)).Status.ShouldBe(HealthStatus.Healthy);
    }

    // ── Degraded: stale beat ──

    [Fact]
    public async Task Degraded_WhenLastBeatOlderThanThreshold()
    {
        var heartbeat = new ConsumerHeartbeat(DateTimeOffset.UtcNow.AddMinutes(-2));

        var result = await CheckAsync(heartbeat);

        result.Status.ShouldBe(HealthStatus.Degraded);
        result.Description.ShouldContain("not polled");
    }
}
