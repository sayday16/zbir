using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Outbox;
using Zbir.Domain.Statistics;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Statistics;

namespace Zbir.Infrastructure.Telegram;

public sealed class MonthlyTopService(
    ZbirDbContext dbContext,
    StatisticsService statistics,
    TimeProvider timeProvider)
{
    public async Task QueueDueAsync(CancellationToken cancellationToken)
    {
        if (MonthlyTop.FindDueMonth(timeProvider.GetUtcNow()) is not { } month)
        {
            return;
        }

        var groupIds = await dbContext.Groups
            .Where(group => group.TelegramChatId != null
                && !dbContext.OutboxMessages.Any(
                    message => message.GroupId == group.Id && message.StatisticsMonth == month))
            .Select(group => group.Id)
            .ToListAsync(cancellationToken);

        foreach (var groupId in groupIds)
        {
            var leaders = await statistics.GetMonthLeadersAsync(groupId, month, cancellationToken);

            if (MonthlyTopText.Format(month, leaders) is { } text)
            {
                await QueueAsync(groupId, month, text, cancellationToken);
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    private async Task QueueAsync(Guid groupId, DateOnly month, string text, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var group = await dbContext.LockGroupAsync(groupId, cancellationToken);
        var isQueued = await dbContext.OutboxMessages.AnyAsync(
            message => message.GroupId == groupId && message.StatisticsMonth == month,
            cancellationToken);

        if (isQueued || group.TelegramChatId is not { } chatId)
        {
            return;
        }

        dbContext.OutboxMessages.Add(OutboxMessage.CreateForMonth(
            groupId,
            chatId,
            text,
            month,
            timeProvider.GetUtcNow()));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
