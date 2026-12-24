using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Zbir.Domain.Groups;
using Zbir.Domain.Payments;
using Zbir.Domain.Reminders;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class ReminderService(
    ZbirDbContext dbContext,
    PaymentService payments,
    ITelegramBotClient bot,
    BotSender sender,
    TimeProvider timeProvider,
    ILogger<ReminderService> logger,
    StatementImporter? importer = null)
{
    public async Task SendDueAsync(CancellationToken cancellationToken)
    {
        var schedules = await dbContext.ReminderSchedules.AsNoTracking()
            .Where(schedule => dbContext.Groups.Any(
                group => group.Id == schedule.GroupId && group.TelegramChatId != null))
            .ToListAsync(cancellationToken);

        foreach (var schedule in schedules)
        {
            if (schedule.FindDueDate(timeProvider.GetUtcNow()) is { } date)
            {
                await RemindGroupAsync(schedule, date, cancellationToken);
            }
        }
    }

    private async Task RemindGroupAsync(ReminderSchedule schedule, DateOnly date, CancellationToken cancellationToken)
    {
        var round = await GetRoundAsync(schedule.GroupId, date, cancellationToken);

        if (round.CompletedAt is not null)
        {
            return;
        }

        var jar = await dbContext.JarConnections.AsNoTracking()
            .SingleOrDefaultAsync(jar => jar.GroupId == schedule.GroupId, cancellationToken);

        if (jar is not null && !await TryImportAsync(schedule.GroupId, cancellationToken))
        {
            return;
        }

        var waitingCount = await dbContext.BankTransactions.CountAsync(
            transaction => transaction.GroupId == schedule.GroupId
                && transaction.Status == BankTransactionStatus.Pending,
            cancellationToken);
        var group = await dbContext.Groups.AsNoTracking()
            .SingleAsync(group => group.Id == schedule.GroupId, cancellationToken);

        if (waitingCount > 0)
        {
            await AskOrganizerAsync(group, round, waitingCount, cancellationToken);
            return;
        }

        var debtors = await GetDebtorsAsync(group.Id, cancellationToken);

        foreach (var debtor in debtors.Where(debtor => debtor.Member.TelegramUserId is not null))
        {
            if (schedule.FindDueDate(timeProvider.GetUtcNow()) != date
                || !await TryRemindAsync(group, round, debtor.Member, jar, cancellationToken))
            {
                return;
            }
        }

        await CompleteAsync(group, round, cancellationToken);
    }

    private async Task<ReminderRound> GetRoundAsync(Guid groupId, DateOnly date, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.LockGroupAsync(groupId, cancellationToken);
        var round = await dbContext.ReminderRounds.AsNoTracking()
            .SingleOrDefaultAsync(round => round.GroupId == groupId && round.Date == date, cancellationToken);

        if (round is null)
        {
            round = ReminderRound.Create(groupId, date);
            dbContext.ReminderRounds.Add(round);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return round;
    }

    private async Task<bool> TryImportAsync(Guid groupId, CancellationToken cancellationToken)
    {
        if (importer is null)
        {
            logger.LogWarning("Reminders are postponed: payment import is off");
            return false;
        }

        try
        {
            await importer.ImportAsync(groupId, cancellationToken);

            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            dbContext.ChangeTracker.Clear();
            logger.LogWarning(
                "Reminders are postponed: payments are not imported: {ErrorType}: {Reason}",
                exception.GetType().Name,
                exception.Message);

            return false;
        }
    }

    private async Task AskOrganizerAsync(
        Group group,
        ReminderRound round,
        int waitingCount,
        CancellationToken cancellationToken)
    {
        logger.LogInformation("Reminders are postponed: {Count} payments are waiting", waitingCount);

        var askedAt = timeProvider.GetUtcNow();
        var isFirst = await dbContext.ReminderRounds
            .Where(stored => stored.GroupId == round.GroupId
                && stored.Date == round.Date
                && stored.OrganizerAskedAt == null)
            .ExecuteUpdateAsync(
                stored => stored.SetProperty(stored => stored.OrganizerAskedAt, askedAt),
                cancellationToken) > 0;

        if (isFirst && group.OrganizerTelegramId is { } organizerId)
        {
            await sender.TrySendAsync(
                organizerId,
                $"У групі «{group.Name}» нерозібрані платежі: {waitingCount}. Розбери їх, і я нагадаю боржникам."
                + $" Чекаю сьогодні до {ReminderSchedule.EndTime:HH\\:mm}.",
                cancellationToken);
        }
    }

    private async Task<IReadOnlyList<MemberAccount>> GetDebtorsAsync(
        Guid groupId,
        CancellationToken cancellationToken) =>
        [.. (await payments.GetAccountsAsync(groupId, cancellationToken)).Where(account => account.BalanceKopecks < 0)];

    private async Task<bool> TryRemindAsync(
        Group group,
        ReminderRound round,
        Member member,
        JarConnection? jar,
        CancellationToken cancellationToken)
    {
        if (await ReserveAsync(round, member.Id, cancellationToken) is not { } reminder)
        {
            return true;
        }

        try
        {
            await bot.SendMessage(
                member.TelegramUserId!.Value,
                FormatReminder(group, reminder.DebtKopecks, jar),
                cancellationToken: cancellationToken);
            reminder.ConfirmSent();
            await dbContext.SaveChangesAsync(CancellationToken.None);

            return true;
        }
        catch (RequestException exception) when (DeliveryFailure.IsRecipientUnavailable(exception))
        {
            logger.LogWarning("The reminder is rejected: {Reason}", exception.Message);
            reminder.Reject();
            await dbContext.SaveChangesAsync(CancellationToken.None);

            return true;
        }
        catch (RequestException exception) when (DeliveryFailure.IsNotDelivered(exception))
        {
            logger.LogWarning("The reminder is not delivered and will be sent later: {Reason}", exception.Message);
            dbContext.Reminders.Remove(reminder);
            await dbContext.SaveChangesAsync(CancellationToken.None);

            return false;
        }
        catch (RequestException exception)
        {
            logger.LogWarning(
                "It is unknown whether the reminder is delivered, it is not repeated: {Reason}",
                exception.Message);

            return false;
        }
    }

    private async Task<Reminder?> ReserveAsync(
        ReminderRound round,
        Guid memberId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.LockGroupAsync(round.GroupId, cancellationToken);
        var isReserved = await dbContext.Reminders.AnyAsync(
            reminder => reminder.GroupId == round.GroupId
                && reminder.MemberId == memberId
                && reminder.Date == round.Date,
            cancellationToken);
        var balance = await dbContext.LedgerEntries
            .Where(entry => entry.GroupId == round.GroupId && entry.MemberId == memberId)
            .SumAsync(entry => entry.AmountKopecks, cancellationToken);

        if (isReserved || balance >= 0)
        {
            return null;
        }

        var reminder = Reminder.Start(round, memberId, -balance, timeProvider.GetUtcNow());
        dbContext.Reminders.Add(reminder);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return reminder;
    }

    private async Task CompleteAsync(Group group, ReminderRound round, CancellationToken cancellationToken)
    {
        var completedAt = timeProvider.GetUtcNow();
        var isFirst = await dbContext.ReminderRounds
            .Where(stored => stored.GroupId == round.GroupId
                && stored.Date == round.Date
                && stored.CompletedAt == null)
            .ExecuteUpdateAsync(
                stored => stored.SetProperty(stored => stored.CompletedAt, completedAt),
                cancellationToken) > 0;

        if (isFirst)
        {
            await ReportUnreachableAsync(group, round, cancellationToken);
        }
    }

    private async Task ReportUnreachableAsync(Group group, ReminderRound round, CancellationToken cancellationToken)
    {
        var rejectedIds = await dbContext.Reminders
            .Where(reminder => reminder.GroupId == round.GroupId
                && reminder.Date == round.Date
                && reminder.Status == ReminderStatus.Rejected)
            .Select(reminder => reminder.MemberId)
            .ToListAsync(cancellationToken);
        string[] unreachable =
        [
            .. (await GetDebtorsAsync(group.Id, cancellationToken))
                .Where(debtor => debtor.Member.TelegramUserId is null || rejectedIds.Contains(debtor.Member.Id))
                .Select(debtor => $"{debtor.Member.DisplayName}: {MoneyText.Format(-debtor.BalanceKopecks)}")
        ];

        if (unreachable.Length > 0 && group.OrganizerTelegramId is { } organizerId)
        {
            await sender.TrySendAsync(
                organizerId,
                $"Не можу написати цим боржникам групи «{group.Name}», нагадай їм особисто:\n"
                + string.Join('\n', unreachable),
                cancellationToken);
        }
    }

    private static string FormatReminder(Group group, long debtKopecks, JarConnection? jar)
    {
        var debt = $"Привіт! За футзал у групі «{group.Name}» у тебе борг {MoneyText.Format(debtKopecks)}.";
        var link = jar?.PaymentUrl is { } url ? $"\n\nПоповнити банку: {url}" : string.Empty;
        var hint = jar is null
            ? "Якщо вже оплатив(-ла), скажи організатору."
            : "Якщо вже оплатив(-ла), оплата з'явиться протягом кількох хвилин.";

        return $"{debt}{link}\n\n{hint} Перевірити: /balance";
    }
}
