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

    public DateTimeOffset? QueuedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public static ReminderRound Create(Guid groupId, DateOnly date) => new(groupId, date);

    public void AskOrganizer(DateTimeOffset askedAt) => OrganizerAskedAt ??= askedAt.ToUniversalTime();

    public void Queue(DateTimeOffset queuedAt)
    {
        if (QueuedAt is not null || CompletedAt is not null)
        {
            throw new InvalidOperationException("The reminders are already queued.");
        }

        QueuedAt = queuedAt.ToUniversalTime();
    }

    public void Complete(DateTimeOffset completedAt)
    {
        if (QueuedAt is null || CompletedAt is not null)
        {
            throw new InvalidOperationException("Only a queued round can be completed once.");
        }

        CompletedAt = completedAt.ToUniversalTime();
    }
}
