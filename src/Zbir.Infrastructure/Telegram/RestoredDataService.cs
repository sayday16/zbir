using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Outbox;
using Zbir.Domain.Reminders;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class RestoredDataService(
    ZbirDbContext dbContext,
    PollService polls,
    MonthlyTopService monthlyTop,
    VotingMessageService votingMessages,
    TimeProvider timeProvider)
{
    private const string Restored = "The database was restored from a backup.";

    public async Task AssumeEverythingSentAsync(CancellationToken cancellationToken)
    {
        await monthlyTop.QueueDueAsync(cancellationToken);
        await votingMessages.QueueDueAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        await CloseMessagesAsync(now, cancellationToken);

        foreach (var schedule in await dbContext.ReminderSchedules.ToListAsync(cancellationToken))
        {
            schedule.Change(schedule.Day, schedule.Time, now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await polls.AssumeSentAsync(cancellationToken);
    }

    private async Task CloseMessagesAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var messages = await dbContext.OutboxMessages
            .Where(message => message.Status == OutboxStatus.Waiting || message.Status == OutboxStatus.Sending)
            .ToListAsync(cancellationToken);
        var reminders = await dbContext.Reminders
            .Where(reminder => reminder.Status == ReminderStatus.Sending)
            .ToListAsync(cancellationToken);

        foreach (var message in messages)
        {
            message.AssumeSent(now, Restored);
        }

        foreach (var reminder in reminders)
        {
            reminder.Finish(ReminderStatus.Unconfirmed);
        }
    }
}
