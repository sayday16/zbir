namespace Zbir.Domain.Reminders;

public enum ReminderStatus
{
    Sending = 1,
    Sent = 2,
    Rejected = 3,
    Unconfirmed = 4,
    Expired = 5,
    Cancelled = 6
}
