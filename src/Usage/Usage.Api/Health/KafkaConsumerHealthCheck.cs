using Microsoft.Extensions.Diagnostics.HealthChecks;
using Usage.Infrastructure.Messaging;

namespace Usage.Api.Health;

/// <summary>
/// Reports the usage.events Kafka consumer as Degraded when its poll loop has gone silent
/// longer than the staleness threshold — a stuck or dead consume thread, not mere idleness
/// (the loop ticks every poll timeout regardless of message volume). Degraded rather than
/// Unhealthy: the service still serves reports and the consumer recovers on rebalance, but
/// ingest has stalled and operators must look.
/// </summary>
public sealed class KafkaConsumerHealthCheck(ConsumerHeartbeat heartbeat, TimeSpan stalenessThreshold) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var sinceLastBeat = DateTimeOffset.UtcNow - heartbeat.LastBeat;

        var result = sinceLastBeat <= stalenessThreshold
            ? HealthCheckResult.Healthy($"Consumer polled {sinceLastBeat.TotalSeconds:F0}s ago.")
            : HealthCheckResult.Degraded(
                $"Consumer has not polled for {sinceLastBeat.TotalSeconds:F0}s "
                + $"(threshold {stalenessThreshold.TotalSeconds:F0}s).");

        return Task.FromResult(result);
    }
}
