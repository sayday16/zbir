using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types.ReplyMarkups;
using Zbir.Domain.Groups;
using Zbir.Domain.Outbox;
using Zbir.Domain.Reminders;
using Zbir.Infrastructure.Messaging;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class OutboxSender(
    ZbirDbContext dbContext,
    ITelegramBotClient bot,
    ReminderConditions conditions,
    TimeProvider timeProvider,
    ILogger<OutboxSender> logger)
{
    private const string Interrupted = "Sending was interrupted.";

    private static readonly TimeSpan ReminderPostponement = TimeSpan.FromMinutes(5);

    public async Task SendDueAsync(CancellationToken cancellationToken)
    {
        await CloseInterruptedAsync(cancellationToken);

        while (await QueryDue().FirstOrDefaultAsync(cancellationToken) is { } next)
        {
            await SendAsync(next, cancellationToken);
        }
    }

    public async Task SendAsync(Guid messageId, CancellationToken cancellationToken)
    {
        var message = await QueryDue().SingleOrDefaultAsync(message => message.Id == messageId, cancellationToken);

        if (message is not null)
        {
            await SendAsync(message, cancellationToken);
        }
    }

    public Task<List<DueMessage>> FindDueAsync(CancellationToken cancellationToken) =>
        QueryDue()
            .Select(message => new DueMessage(message.Id, message.NextAttemptAt))
            .ToListAsync(cancellationToken);

    public async Task CloseInterruptedAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var interruptedSince = now - OutboxMessage.SendingTimeout;
        var messages = await dbContext.OutboxMessages
            .Where(message => message.Status == OutboxStatus.Sending && message.LastAttemptAt <= interruptedSince)
            .ToListAsync(cancellationToken);

        foreach (var message in messages)
        {
            message.MarkUnconfirmed(now, Interrupted);
            await SaveAsync(message);
        }

        dbContext.ChangeTracker.Clear();
    }

    private IQueryable<OutboxMessage> QueryDue()
    {
        var now = timeProvider.GetUtcNow();

        return dbContext.OutboxMessages.AsNoTracking()
            .Where(message => message.Status == OutboxStatus.Waiting && message.NextAttemptAt <= now)
            .OrderBy(message => message.Kind == OutboxKind.Reminder)
            .ThenBy(message => message.NextAttemptAt)
            .ThenBy(message => message.Id);
    }

    private async Task SendAsync(OutboxMessage next, CancellationToken cancellationToken)
    {
        if (await TryStartAsync(next, cancellationToken) is { } message)
        {
            await DeliverAsync(message, cancellationToken);
        }

        dbContext.ChangeTracker.Clear();
    }

    private async Task<OutboxMessage?> TryStartAsync(OutboxMessage next, CancellationToken cancellationToken)
    {
        if (next.Kind == OutboxKind.Reminder
            && timeProvider.GetUtcNow() < next.ExpiresAt
            && !await conditions.EnsureFreshPaymentsAsync(next.GroupId, cancellationToken))
        {
            await PostponeRemindersAsync(next.GroupId, cancellationToken);
            return null;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var group = await dbContext.LockGroupAsync(next.GroupId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var message = await dbContext.OutboxMessages.SingleOrDefaultAsync(
            message => message.Id == next.Id
                && message.Status == OutboxStatus.Waiting
                && message.NextAttemptAt <= now,
            cancellationToken);

        if (message is null)
        {
            return null;
        }

        if (now >= message.ExpiresAt)
        {
            message.Expire(now);
        }
        else if (message.Kind != OutboxKind.Reminder
            || await PrepareReminderAsync(group, message, now, cancellationToken))
        {
            message.StartAttempt(now);
        }

        await SaveAsync(message);
        await transaction.CommitAsync(cancellationToken);

        return message.Status == OutboxStatus.Sending ? message : null;
    }

    private async Task<bool> PrepareReminderAsync(
        Group group,
        OutboxMessage message,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var reminder = await FindReminderAsync(message, cancellationToken);
        var isOn = await dbContext.ReminderSchedules
            .AnyAsync(schedule => schedule.GroupId == group.Id, cancellationToken);
        var balance = await dbContext.LedgerEntries
            .Where(entry => entry.GroupId == group.Id && entry.MemberId == reminder.MemberId)
            .SumAsync(entry => entry.AmountKopecks, cancellationToken);

        if (!isOn || balance >= 0)
        {
            message.Cancel(now);
            return false;
        }

        var round = await dbContext.ReminderRounds.SingleAsync(
            round => round.GroupId == group.Id && round.Date == reminder.Date,
            cancellationToken);

        if (await conditions.HasUnreviewedPaymentsAsync(group, round, cancellationToken))
        {
            await PostponeRemindersAsync(group.Id, cancellationToken);
            return false;
        }

        var jar = await dbContext.JarConnections.AsNoTracking()
            .SingleOrDefaultAsync(jar => jar.GroupId == group.Id, cancellationToken);
        reminder.ChangeDebt(-balance);
        message.ChangeText(ReminderText.FormatReminder(group, reminder.DebtKopecks, jar));

        return true;
    }

    private async Task DeliverAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        TimeSpan? requestedDelay = null;

        try
        {
            await bot.SendMessage(
                message.ChatId,
                message.Text,
                replyMarkup: CreateMarkup(message),
                cancellationToken: cancellationToken);
            message.ConfirmSent(timeProvider.GetUtcNow());
        }
        catch (RequestException exception) when (DeliveryFailure.FindNewChat(exception) is { } newChatId)
        {
            message.RetryLater(timeProvider.GetUtcNow(), exception.Message);
            message.MoveChat(newChatId);
        }
        catch (RequestException exception) when (DeliveryFailure.IsRecipientUnavailable(exception))
        {
            message.Reject(timeProvider.GetUtcNow(), exception.Message);
        }
        catch (RequestException exception) when (DeliveryFailure.IsNotDelivered(exception))
        {
            requestedDelay = DeliveryFailure.FindRequestedDelay(exception);
            message.RetryLater(timeProvider.GetUtcNow(), exception.Message, requestedDelay);
            logger.LogWarning(
                "Message {MessageId} ({Kind}) is not delivered and will be sent again: {Reason}",
                message.Id,
                message.Kind,
                message.Reason);
        }
        catch (RequestException exception)
        {
            message.MarkUnconfirmed(timeProvider.GetUtcNow(), exception.Message);
        }

        await SaveAsync(message);

        if (requestedDelay is { } delay)
        {
            await PostponeAsync(dbContext.OutboxMessages, delay, cancellationToken);
        }
    }

    private Task PostponeRemindersAsync(Guid groupId, CancellationToken cancellationToken) =>
        PostponeAsync(
            dbContext.OutboxMessages.Where(
                message => message.GroupId == groupId && message.Kind == OutboxKind.Reminder),
            ReminderPostponement,
            cancellationToken);

    private Task PostponeAsync(
        IQueryable<OutboxMessage> messages,
        TimeSpan delay,
        CancellationToken cancellationToken)
    {
        var until = timeProvider.GetUtcNow() + delay;

        return messages
            .Where(message => message.Status == OutboxStatus.Waiting && message.NextAttemptAt < until)
            .ExecuteUpdateAsync(
                update => update.SetProperty(
                    message => message.NextAttemptAt,
                    message => message.ExpiresAt < until ? message.ExpiresAt : until),
                cancellationToken);
    }

    private async Task SaveAsync(OutboxMessage message)
    {
        if (FindReminderResult(message.Status) is { } result)
        {
            if (message.Kind == OutboxKind.Reminder)
            {
                (await FindReminderAsync(message, CancellationToken.None)).Finish(result);
            }

            logger.Log(
                message.Status is OutboxStatus.Sent or OutboxStatus.Cancelled ? LogLevel.Information : LogLevel.Warning,
                "Message {MessageId} ({Kind}) is finished: {Status}. {Reason}",
                message.Id,
                message.Kind,
                message.Status,
                message.Reason);
        }

        await dbContext.SaveChangesAsync(CancellationToken.None);
    }

    private Task<Reminder> FindReminderAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        dbContext.Reminders.SingleAsync(
            reminder => reminder.GroupId == message.GroupId
                && reminder.MemberId == message.ReminderMemberId
                && reminder.Date == message.ReminderDate,
            cancellationToken);

    private static ReminderStatus? FindReminderResult(OutboxStatus status) => status switch
    {
        OutboxStatus.Sent => ReminderStatus.Sent,
        OutboxStatus.Unconfirmed => ReminderStatus.Unconfirmed,
        OutboxStatus.Rejected => ReminderStatus.Rejected,
        OutboxStatus.Expired => ReminderStatus.Expired,
        OutboxStatus.Cancelled => ReminderStatus.Cancelled,
        _ => null
    };

    private static InlineKeyboardMarkup? CreateMarkup(OutboxMessage message) => message switch
    {
        { Buttons.Count: 0 } => null,
        { Kind: OutboxKind.PaymentReview } => PaymentCard.CreateMarkup(message.Buttons),
        _ => new InlineKeyboardMarkup(message.Buttons.Select(
            button => InlineKeyboardButton.WithCallbackData(button.Text, button.Data)))
    };
}
