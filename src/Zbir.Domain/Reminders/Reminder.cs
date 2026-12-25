namespace Zbir.Domain.Reminders;

public sealed class Reminder
{
    private Reminder(Guid groupId, Guid memberId, DateOnly date, long debtKopecks, DateTimeOffset startedAt)
    {
        GroupId = groupId;
        MemberId = memberId;
        Date = date;
        DebtKopecks = debtKopecks;
        StartedAt = startedAt;
        Status = ReminderStatus.Sending;
    }

    public Guid GroupId { get; private set; }

    public Guid MemberId { get; private set; }

    public DateOnly Date { get; private set; }

    public long DebtKopecks { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public ReminderStatus Status { get; private set; }

    public static Reminder Start(ReminderRound round, Guid memberId, long debtKopecks, DateTimeOffset startedAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(debtKopecks);

        return new Reminder(round.GroupId, memberId, round.Date, debtKopecks, startedAt.ToUniversalTime());
    }

    public void ChangeDebt(long debtKopecks)
    {
        EnsureSending();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(debtKopecks);
        DebtKopecks = debtKopecks;
    }

    public void Finish(ReminderStatus status)
    {
        EnsureSending();

        if (status == ReminderStatus.Sending)
        {
            throw new ArgumentException("A finished reminder needs a final status.", nameof(status));
        }

        Status = status;
    }

    private void EnsureSending()
    {
        if (Status != ReminderStatus.Sending)
        {
            throw new InvalidOperationException("Only a reminder that is being sent can be changed.");
        }
    }
}
