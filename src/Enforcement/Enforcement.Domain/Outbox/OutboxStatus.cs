namespace Enforcement.Domain.Outbox;

public enum OutboxStatus
{
    Pending,
    Processing,
    Done
}
