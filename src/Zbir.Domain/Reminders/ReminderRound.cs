namespace Zbir.Domain.Reminders;

public sealed class ReminderRound
{
    private ReminderRound(Guid groupId, DateOnly date)
    {
        GroupId = groupId;
        Date = date;
    }

    public Guid GroupId { get; private set; }

    public DateOnly Date { get; private set; }

    public DateTimeOffset? OrganizerAskedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public static ReminderRound Create(Guid groupId, DateOnly date) => new(groupId, date);
}
