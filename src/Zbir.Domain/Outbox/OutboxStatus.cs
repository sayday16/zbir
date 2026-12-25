namespace Zbir.Domain.Outbox;

public enum OutboxStatus
{
    Waiting = 1,
    Sending = 2,
    Sent = 3,
    Unconfirmed = 4,
    Rejected = 5,
    Expired = 6,
    Cancelled = 7
}
