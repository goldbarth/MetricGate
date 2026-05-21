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

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        db.SaveChangesAsync(ct);
}
