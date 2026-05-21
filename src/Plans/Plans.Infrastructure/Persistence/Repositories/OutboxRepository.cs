using Microsoft.EntityFrameworkCore;
using Plans.Domain.Outbox;

namespace Plans.Infrastructure.Persistence.Repositories;

internal sealed class OutboxRepository(PlansDbContext db) : IOutboxRepository
{
    public Task AddAsync(OutboxEntry entry, CancellationToken ct = default) =>
        db.OutboxEntries.AddAsync(entry, ct).AsTask();

    public async Task<IReadOnlyList<OutboxEntry>> GetPendingAsync(int batchSize, CancellationToken ct = default) =>
        await db.OutboxEntries
            .Where(e => e.Status == OutboxStatus.Pending)
            .OrderBy(e => e.CreatedAt)
            .Take(batchSize)
            .ToListAsync(ct);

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
