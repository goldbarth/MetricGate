namespace Plans.Domain.Outbox;

public interface IOutboxRepository
{
    Task AddAsync(OutboxEntry entry, CancellationToken ct = default);
    Task<IReadOnlyList<OutboxEntry>> GetPendingAsync(int batchSize, CancellationToken ct = default);
    Task<IReadOnlyList<OutboxEntry>> LockAndGetPendingAsync(int batchSize, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
