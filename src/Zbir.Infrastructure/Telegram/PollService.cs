using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Zbir.Domain;
using Zbir.Domain.Groups;
using Zbir.Domain.Outbox;
using Zbir.Domain.Polls;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;
using Game = Zbir.Domain.Games.Game;

namespace Zbir.Infrastructure.Telegram;

public sealed class PollService(
    ZbirDbContext dbContext,
    ITelegramBotClient bot,
    BotProfile profile,
    BotSender sender,
    TimeProvider timeProvider,
    ILogger<PollService> logger)
{
    private const int WillComeOption = 0;

    private static readonly string[] DayNames =
        ["неділя", "понеділок", "вівторок", "середа", "четвер", "п'ятниця", "субота"];

    public async Task<bool> SendDueAsync(CancellationToken cancellationToken)
    {
        await ReportStuckAsync(cancellationToken);
        var isEverythingDelivered = true;

        foreach (var (groupId, gameStartsAt) in await FindGamesToPollAsync(cancellationToken))
        {
            var result = await SendAsync(groupId, gameStartsAt, retriesUnconfirmed: false, cancellationToken);
            isEverythingDelivered &= result is not PollSendResult.NotDelivered;
        }

        return isEverythingDelivered;
    }

    public async Task AssumeSentAsync(CancellationToken cancellationToken)
    {
        foreach (var (groupId, gameStartsAt) in await FindGamesToPollAsync(cancellationToken))
        {
            var (group, poll) = await ReserveAsync(
                groupId,
                gameStartsAt,
                retriesUnconfirmed: false,
                cancellationToken);

            if (poll is not null)
            {
                await MarkUnconfirmedAsync(group, poll, cancellationToken);
            }
        }
    }

    public async Task SendByOrganizerAsync(Message message, CancellationToken cancellationToken)
    {
        var group = await dbContext.Groups.AsNoTracking()
            .SingleOrDefaultAsync(group => group.TelegramChatId == message.Chat.Id, cancellationToken);

        if (group is null)
        {
            await sender.TrySendAsync(
                message.Chat.Id,
                "Напиши цю команду в чаті підключеної групи.",
                cancellationToken);
            return;
        }

        if (message.SenderChat is not null || message.From?.Id != group.OrganizerTelegramId)
        {
            await sender.TrySendAsync(message.Chat.Id, "Голосувалку запускає лише організатор.", cancellationToken);
            return;
        }

        var schedule = await dbContext.PollSchedules.AsNoTracking()
            .SingleOrDefaultAsync(schedule => schedule.GroupId == group.Id, cancellationToken);

        if (schedule is null)
        {
            await sender.TrySendAsync(message.Chat.Id, "Розклад ігор ще не задано.", cancellationToken);
            return;
        }

        var result = await SendAsync(
            group.Id,
            schedule.FindNextGame(timeProvider.GetUtcNow()),
            retriesUnconfirmed: true,
            cancellationToken);

        if (result is PollSendResult.AlreadyExists)
        {
            await sender.TrySendAsync(message.Chat.Id, "Голосувалка на цю гру вже є.", cancellationToken);
        }
        else if (result is PollSendResult.NotDelivered)
        {
            await sender.TrySendAsync(
                message.Chat.Id,
                "Не вдалося створити голосувалку. Перевір, чи боту дозволено надсилати опитування.",
                cancellationToken);
        }
    }

    public async Task RecordVoteAsync(PollAnswer answer, CancellationToken cancellationToken)
    {
        if (answer.User is not { } user)
        {
            return;
        }

        var poll = await dbContext.GamePolls.AsNoTracking()
            .SingleOrDefaultAsync(poll => poll.TelegramPollId == answer.PollId, cancellationToken);

        if (poll is null)
        {
            logger.LogWarning("A vote for an unknown poll is skipped");
            return;
        }

        var vote = await dbContext.PollVotes.SingleOrDefaultAsync(
            vote => vote.GamePollId == poll.Id && vote.TelegramUserId == user.Id,
            cancellationToken);
        var willCome = answer.OptionIds.Contains(WillComeOption);
        var now = timeProvider.GetUtcNow();

        if (answer.OptionIds.Length == 0)
        {
            if (vote is not null)
            {
                dbContext.PollVotes.Remove(vote);
            }
        }
        else if (vote is null)
        {
            dbContext.PollVotes.Add(PollVote.Create(poll, user.Id, willCome, now));
        }
        else
        {
            vote.Change(willCome, now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<List<(Guid GroupId, DateTimeOffset GameStartsAt)>> FindGamesToPollAsync(
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var schedules = await dbContext.PollSchedules.AsNoTracking()
            .Where(schedule => dbContext.Groups.Any(
                group => group.Id == schedule.GroupId && group.TelegramChatId != null))
            .ToListAsync(cancellationToken);

        return [.. schedules
            .Select(schedule => (schedule.GroupId, StartsAt: schedule.FindGameToPoll(now)))
            .Where(game => game.StartsAt is not null)
            .Select(game => (game.GroupId, game.StartsAt!.Value))];
    }

    private async Task<PollSendResult> SendAsync(
        Guid groupId,
        DateTimeOffset gameStartsAt,
        bool retriesUnconfirmed,
        CancellationToken cancellationToken)
    {
        var joinButton = await sender.CreateJoinButtonAsync(groupId, cancellationToken);
        var (group, poll) = await ReserveAsync(groupId, gameStartsAt, retriesUnconfirmed, cancellationToken);

        if (poll is null)
        {
            return PollSendResult.AlreadyExists;
        }

        try
        {
            var message = await bot.SendPoll(
                group.TelegramChatId!.Value,
                FormatQuestion(gameStartsAt),
                ["+", "-"],
                isAnonymous: false,
                allowsRevoting: true,
                replyMarkup: joinButton,
                cancellationToken: cancellationToken);
            poll.ConfirmSent(message.Poll!.Id);
            await dbContext.SaveChangesAsync(CancellationToken.None);

            return PollSendResult.Sent;
        }
        catch (RequestException exception) when (DeliveryFailure.IsNotDelivered(exception))
        {
            logger.LogWarning("The poll is not delivered: {Reason}", exception.Message);

            if ((exception as ApiRequestException)?.Parameters?.MigrateToChatId is { } newChatId)
            {
                group.MoveChat(newChatId);
            }

            dbContext.GamePolls.Remove(poll);
            await dbContext.SaveChangesAsync(CancellationToken.None);

            return PollSendResult.NotDelivered;
        }
        catch (RequestException exception)
        {
            logger.LogWarning("It is unknown whether the poll is delivered: {Reason}", exception.Message);
            await MarkUnconfirmedAsync(group, poll, cancellationToken);

            return PollSendResult.Unconfirmed;
        }
    }

    private async Task<(Group Group, GamePoll? Poll)> ReserveAsync(
        Guid groupId,
        DateTimeOffset gameStartsAt,
        bool retriesUnconfirmed,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var group = await dbContext.LockGroupAsync(groupId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var game = await dbContext.Games
            .Where(game => game.GroupId == groupId && game.StartsAt == gameStartsAt)
            .OrderBy(game => game.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (game is null)
        {
            game = Game.Create(groupId, gameStartsAt, now, group.Format);
            dbContext.Games.Add(game);
        }

        var existingPoll = await dbContext.GamePolls
            .SingleOrDefaultAsync(poll => poll.GroupId == groupId && poll.GameId == game.Id, cancellationToken);

        if (existingPoll is not null)
        {
            if (!retriesUnconfirmed || existingPoll.Status != GamePollStatus.Unconfirmed)
            {
                return (group, null);
            }

            dbContext.GamePolls.Remove(existingPoll);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var poll = GamePoll.Start(game, now);
        dbContext.GamePolls.Add(poll);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (group, poll);
    }

    private async Task ReportStuckAsync(CancellationToken cancellationToken)
    {
        var stuckSince = timeProvider.GetUtcNow() - GamePoll.SendingTimeout;
        var stuckPolls = await dbContext.GamePolls
            .Where(poll => poll.Status == GamePollStatus.Sending && poll.StartedAt <= stuckSince)
            .ToListAsync(cancellationToken);

        foreach (var poll in stuckPolls)
        {
            var group = await dbContext.Groups.SingleAsync(group => group.Id == poll.GroupId, cancellationToken);
            await MarkUnconfirmedAsync(group, poll, cancellationToken);
        }
    }

    private async Task MarkUnconfirmedAsync(Group group, GamePoll poll, CancellationToken cancellationToken)
    {
        var username = await profile.GetUsernameAsync(cancellationToken);
        poll.MarkUnconfirmed();

        if (group.OrganizerTelegramId is { } organizerId)
        {
            dbContext.OutboxMessages.Add(OutboxMessage.Create(
                group.Id,
                OutboxKind.PollCheck,
                organizerId,
                $"Не знаю, чи з'явилася голосувалка в групі «{group.Name}». Якщо її там немає, напиши в групі"
                + $" /poll@{username}. Якщо є, видали її та напиши те саме, бо її голоси не зберігаються.",
                timeProvider.GetUtcNow()));
        }

        await dbContext.SaveChangesAsync(CancellationToken.None);
    }

    private static string FormatQuestion(DateTimeOffset gameStartsAt)
    {
        var localTime = KyivTime.ToLocal(gameStartsAt);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"Гра: {DayNames[(int)localTime.DayOfWeek]}, {localTime:dd.MM} о {localTime:HH:mm}. Будеш?");
    }
}
