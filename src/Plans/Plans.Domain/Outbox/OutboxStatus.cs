namespace Plans.Domain.Outbox;

public enum OutboxStatus
{
    Pending,
    Processing,
    Done
}
