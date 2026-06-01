using Microsoft.Extensions.Logging;
using Usage.Contracts.Events;

namespace Usage.Application.Events;

/// <summary>
/// Temporary handler that structurally logs each consumed usage event.
/// Real persistence (idempotent insert into the partitioned table) replaces this
/// in #46. Intentionally does not log <see cref="UsageEventMessage.ApiKeyHash"/> —
/// the hash is security-sensitive and never belongs in a log line.
/// </summary>
public sealed class LoggingUsageEventHandler(ILogger<LoggingUsageEventHandler> logger)
    : IUsageEventHandler
{
    public Task HandleAsync(UsageEventMessage message, CancellationToken ct = default)
    {
        logger.LogInformation(
            "Usage event consumed: tenant {TenantId} plan {PlanId} allowed {Allowed} " +
            "denyReason {DenyReason} occurredAt {OccurredAt:O}",
            message.TenantId,
            message.PlanId,
            message.Allowed,
            message.DenyReason ?? "-",
            message.OccurredAt);

        return Task.CompletedTask;
    }
}
