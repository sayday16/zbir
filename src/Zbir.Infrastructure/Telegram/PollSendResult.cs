namespace Zbir.Infrastructure.Telegram;

public enum PollSendResult
{
    Sent,
    AlreadyExists,
    NotDelivered,
    Unconfirmed
}
