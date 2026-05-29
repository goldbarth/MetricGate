namespace Enforcement.Domain.Outbox;

public interface IOutboxRepository
{
    Task<int> CountPendingAsync(CancellationToken ct = default);
    Task AddAsync(OutboxEntry entry, CancellationToken ct = default);
    Task<IReadOnlyList<OutboxEntry>> LockAndGetPendingAsync(int batchSize, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
