using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Outbox;
using Zbir.Domain.Reminders;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class ReminderReportService(
    ZbirDbContext dbContext,
    PaymentService payments,
    TimeProvider timeProvider)
{
    public async Task CompleteRoundsAsync(CancellationToken cancellationToken)
    {
        var rounds = await dbContext.ReminderRounds.AsNoTracking()
            .Where(round => round.QueuedAt != null
                && round.CompletedAt == null
                && !dbContext.OutboxMessages.Any(message => message.GroupId == round.GroupId
                    && message.ReminderDate == round.Date
                    && (message.Status == OutboxStatus.Waiting || message.Status == OutboxStatus.Sending)))
            .ToListAsync(cancellationToken);

        foreach (var round in rounds)
        {
            await CompleteAsync(round.GroupId, round.Date, cancellationToken);
            dbContext.ChangeTracker.Clear();
        }
    }

    private async Task CompleteAsync(Guid groupId, DateOnly date, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var group = await dbContext.LockGroupAsync(groupId, cancellationToken);
        var round = await dbContext.ReminderRounds
            .SingleAsync(round => round.GroupId == groupId && round.Date == date, cancellationToken);

        if (round.CompletedAt is not null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        round.Complete(now);
        var statuses = await dbContext.Reminders
            .Where(reminder => reminder.GroupId == groupId && reminder.Date == date)
            .ToDictionaryAsync(reminder => reminder.MemberId, reminder => reminder.Status, cancellationToken);
        var notReminded = new List<string>();
        var unconfirmed = new List<string>();

        foreach (var (member, balance) in await payments.GetAccountsAsync(groupId, cancellationToken))
        {
            if (balance >= 0)
            {
                continue;
            }

            var line = $"{member.DisplayName}: {MoneyText.Format(-balance)}";
            var isReminded = statuses.TryGetValue(member.Id, out var status);

            if (status is ReminderStatus.Unconfirmed or ReminderStatus.Sending)
            {
                unconfirmed.Add(line);
            }
            else if (status is ReminderStatus.Rejected or ReminderStatus.Expired
                || !isReminded && member.TelegramUserId is null)
            {
                notReminded.Add(line);
            }
        }

        if (notReminded.Count + unconfirmed.Count > 0 && group.OrganizerTelegramId is { } organizerId)
        {
            dbContext.OutboxMessages.Add(OutboxMessage.Create(
                groupId,
                OutboxKind.ReminderReport,
                organizerId,
                ReminderText.FormatReport(group, notReminded, unconfirmed),
                now));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
