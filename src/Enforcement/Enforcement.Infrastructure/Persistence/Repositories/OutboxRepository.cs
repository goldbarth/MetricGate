using Enforcement.Domain.Outbox;
using Microsoft.EntityFrameworkCore;

namespace Enforcement.Infrastructure.Persistence.Repositories;

internal sealed class OutboxRepository(EnforcementDbContext db) : IOutboxRepository
{
    public Task<int> CountPendingAsync(CancellationToken ct = default) =>
        db.OutboxEntries.CountAsync(e => e.Status == OutboxStatus.Pending, ct);

    public Task AddAsync(OutboxEntry entry, CancellationToken ct = default) =>
        db.OutboxEntries.AddAsync(entry, ct).AsTask();

    public async Task<IReadOnlyList<OutboxEntry>> LockAndGetPendingAsync(int batchSize, CancellationToken ct = default)
    {
        var entries = await db.OutboxEntries
            .FromSqlRaw(
                """
                SELECT * FROM "OutboxEntries"
                WHERE "Status" = 0
                ORDER BY "CreatedAt"
                LIMIT {0}
                FOR UPDATE SKIP LOCKED
                """,
                batchSize)
            .ToListAsync(ct);

        if (entries.Count == 0) return entries;

        var now = DateTimeOffset.UtcNow;
        foreach (var entry in entries)
            entry.Lock(now);

        await db.SaveChangesAsync(ct);
        return entries;
    }

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        db.SaveChangesAsync(ct);
}
