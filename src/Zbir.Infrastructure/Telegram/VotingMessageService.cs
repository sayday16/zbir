using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Domain.Outbox;
using Zbir.Domain.Voting;
using Zbir.Infrastructure.Games;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Voting;

namespace Zbir.Infrastructure.Telegram;

public sealed class VotingMessageService(
    ZbirDbContext dbContext,
    PlayerVoteService votes,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan LongestVoting = TimeSpan.FromDays(3);

    public async Task QueueDueAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var earliestStart = now - LongestVoting;
        var latestStart = now - PlayerVoting.StartDelay;
        var games = await dbContext.Games.AsNoTracking()
            .Where(game => game.StartsAt > earliestStart
                && game.StartsAt <= latestStart
                && dbContext.Groups.Any(group => group.Id == game.GroupId && group.TelegramChatId != null))
            .OrderBy(game => game.StartsAt)
            .Select(game => new { game.Id, game.GroupId, game.StartsAt })
            .ToListAsync(cancellationToken);

        foreach (var game in games)
        {
            if (FindDueKind(game.StartsAt, now) is { } kind
                && !await IsQueuedAsync(game.Id, kind, cancellationToken))
            {
                await QueueAsync(game.GroupId, game.Id, kind, cancellationToken);
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    private static OutboxKind? FindDueKind(DateTimeOffset gameStartsAt, DateTimeOffset now)
    {
        if (now < PlayerVoting.GetEnd(gameStartsAt))
        {
            return OutboxKind.VotingOpened;
        }

        return now < PlayerVoting.GetResultEnd(gameStartsAt) ? OutboxKind.VotingResult : null;
    }

    private async Task QueueAsync(
        Guid groupId,
        Guid gameId,
        OutboxKind kind,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var group = await dbContext.LockGroupAsync(groupId, cancellationToken);
        var game = await dbContext.LoadGameAsync(gameId, cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (group.TelegramChatId is not { } chatId
            || FindDueKind(game.StartsAt, now) != kind
            || await IsQueuedAsync(gameId, kind, cancellationToken)
            || await CreateTextAsync(game, kind, now, cancellationToken) is not { } text)
        {
            return;
        }

        dbContext.OutboxMessages.Add(OutboxMessage.CreateForVoting(game, kind, chatId, text, now));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<string?> CreateTextAsync(
        Game game,
        OutboxKind kind,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (kind == OutboxKind.VotingOpened)
        {
            return PlayerVoting.GetPhase(game, now) == VotingPhase.Open
                ? VotingText.FormatOpened(game.StartsAt)
                : null;
        }

        var result = await votes.CountAsync(game, cancellationToken);
        var names = await dbContext.Members
            .Where(member => member.GroupId == game.GroupId && result.WinnerIds.Contains(member.Id))
            .OrderBy(member => member.DisplayName)
            .ThenBy(member => member.Id)
            .Select(member => member.DisplayName)
            .ToListAsync(cancellationToken);

        return VotingText.FormatResult(names, result.WinnerVotes);
    }

    private Task<bool> IsQueuedAsync(Guid gameId, OutboxKind kind, CancellationToken cancellationToken) =>
        dbContext.OutboxMessages.AnyAsync(
            message => message.GameId == gameId && message.Kind == kind,
            cancellationToken);
}
