using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Usage.Application.Events;
using Usage.Contracts.Events;
using Usage.Infrastructure.Persistence;

namespace Usage.Infrastructure.Events;

/// <summary>
/// Persists a consumed usage event into the partitioned <c>UsageEvents</c> table.
/// Idempotency is enforced by the unique (EventId, Timestamp) index via
/// <c>ON CONFLICT DO NOTHING</c>: a Kafka redelivery of the same event inserts
/// zero rows and is logged at info, not treated as an error. The single insert
/// carries the whole dedup cost — there is no extra lookup query.
/// </summary>
internal sealed class PersistingUsageEventHandler(
    UsageDbContext dbContext,
    ILogger<PersistingUsageEventHandler> logger) : IUsageEventHandler
{
    public async Task HandleAsync(UsageEventMessage message, CancellationToken ct = default)
    {
        var id = Guid.NewGuid();

        // Endpoint and ResponseTimeMs are caller-supplied and absent from the event,
        // so they persist as null (see #45).
        string? endpoint = null;
        int? responseTimeMs = null;

        var rowsInserted = await dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "UsageEvents"
                ("Id", "Timestamp", "EventId", "TenantId", "ApiKeyId", "Endpoint", "Allowed", "ResponseTimeMs")
            VALUES ({id}, {message.OccurredAt}, {message.EventId}, {message.TenantId}, {message.ApiKeyId}, {endpoint}, {message.Allowed}, {responseTimeMs})
            ON CONFLICT ("EventId", "Timestamp") DO NOTHING
            """,
            ct);

        if (rowsInserted == 0)
        {
            logger.LogInformation(
                "Duplicate usage event {EventId} at {Timestamp:O} ignored.",
                message.EventId, message.OccurredAt);
        }
    }
}
