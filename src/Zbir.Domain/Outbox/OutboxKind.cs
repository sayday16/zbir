namespace Zbir.Domain.Outbox;

public enum OutboxKind
{
    Reminder = 1,
    ReviewRequest = 2,
    ReminderReport = 3,
    PollCheck = 4,
    JoinRequest = 5,
    JoinResult = 6,
    PaymentReview = 7,
    MonthlyTop = 8,
    VotingOpened = 9,
    VotingResult = 10
}
