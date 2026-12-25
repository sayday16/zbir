using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Outbox;
using Zbir.Domain.Reminders;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class ReminderService(
    ZbirDbContext dbContext,
    PaymentService payments,
    ReminderConditions conditions,
    TimeProvider timeProvider)
{
    public async Task QueueDueAsync(CancellationToken cancellationToken)
    {
        var schedules = await dbContext.ReminderSchedules.AsNoTracking()
            .Where(schedule => dbContext.Groups.Any(
                group => group.Id == schedule.GroupId && group.TelegramChatId != null))
            .ToListAsync(cancellationToken);

        foreach (var schedule in schedules)
        {
            if (schedule.FindDueDate(timeProvider.GetUtcNow()) is { } date
                && !await IsQueuedAsync(schedule.GroupId, date, cancellationToken)
                && await conditions.EnsureFreshPaymentsAsync(schedule.GroupId, cancellationToken)
                && schedule.FindDueDate(timeProvider.GetUtcNow()) == date)
            {
                await QueueAsync(schedule.GroupId, date, cancellationToken);
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    private Task<bool> IsQueuedAsync(Guid groupId, DateOnly date, CancellationToken cancellationToken) =>
        dbContext.ReminderRounds.AnyAsync(
            round => round.GroupId == groupId
                && round.Date == date
                && (round.QueuedAt != null || round.CompletedAt != null),
            cancellationToken);

    private async Task QueueAsync(Guid groupId, DateOnly date, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var group = await dbContext.LockGroupAsync(groupId, cancellationToken);

        if (await IsQueuedAsync(groupId, date, cancellationToken))
        {
            return;
        }

        var round = await dbContext.ReminderRounds
            .SingleOrDefaultAsync(round => round.GroupId == groupId && round.Date == date, cancellationToken);

        if (round is null)
        {
            round = ReminderRound.Create(groupId, date);
            dbContext.ReminderRounds.Add(round);
        }

        if (!await conditions.HasUnreviewedPaymentsAsync(group, round, cancellationToken))
        {
            var now = timeProvider.GetUtcNow();
            var jar = await dbContext.JarConnections.AsNoTracking()
                .SingleOrDefaultAsync(jar => jar.GroupId == groupId, cancellationToken);
            var remindedIds = await dbContext.Reminders
                .Where(reminder => reminder.GroupId == groupId && reminder.Date == date)
                .Select(reminder => reminder.MemberId)
                .ToListAsync(cancellationToken);

            foreach (var (member, balance) in await payments.GetAccountsAsync(groupId, cancellationToken))
            {
                if (balance < 0 && member.TelegramUserId is { } userId && !remindedIds.Contains(member.Id))
                {
                    var reminder = Reminder.Start(round, member.Id, -balance, now);
                    dbContext.Reminders.Add(reminder);
                    dbContext.OutboxMessages.Add(OutboxMessage.CreateForReminder(
                        reminder,
                        userId,
                        ReminderText.FormatReminder(group, reminder.DebtKopecks, jar),
                        now));
                }
            }

            round.Queue(now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
