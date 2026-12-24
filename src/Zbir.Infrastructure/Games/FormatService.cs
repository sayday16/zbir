using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Games;

public sealed class FormatService(ZbirDbContext dbContext)
{
    public async Task<GroupSummary> SetForGroupAsync(
        long telegramUserId,
        Guid groupId,
        MatchFormatState input,
        int teamCount,
        CancellationToken cancellationToken)
    {
        await EnsureMemberAsync(telegramUserId, groupId, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var group = await dbContext.LockGroupAsync(groupId, cancellationToken);

        if (group.OrganizerTelegramId != telegramUserId)
        {
            throw new GameException(GameErrorKind.Forbidden, GameErrors.OrganizerOnly);
        }

        var format = input.ToFormat();

        if (teamCount is < Game.MinTeams or > Game.MaxTeams)
        {
            throw new GameException(GameErrorKind.Invalid, GameErrors.TeamCount);
        }

        group.SetGameFormat(format, teamCount);
        var games = await dbContext.Games
            .Where(game => game.GroupId == groupId
                && !game.HasOwnFormat
                && !dbContext.Matches.Any(match => match.GameId == game.Id))
            .ToListAsync(cancellationToken);

        foreach (var game in games)
        {
            game.FollowGroupFormat(format);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new GroupSummary(
            group.Id,
            group.Name,
            IsOrganizer: true,
            MatchFormatState.From(group.Format),
            group.TeamCount);
    }

    public async Task SetForGameAsync(
        GameCaller caller,
        MatchFormatState input,
        CancellationToken cancellationToken)
    {
        caller.EnsureOrganizer();
        var format = input.ToFormat();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.LockGroupAsync(caller.GroupId, cancellationToken);

        if (await dbContext.Matches.AnyAsync(match => match.GameId == caller.GameId, cancellationToken))
        {
            throw new GameException(GameErrorKind.Conflict, GameErrors.FormatLocked);
        }

        var game = await dbContext.Games.SingleAsync(game => game.Id == caller.GameId, cancellationToken);
        game.SetOwnFormat(format);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task EnsureMemberAsync(long telegramUserId, Guid groupId, CancellationToken cancellationToken)
    {
        if (!await dbContext.Members.AnyAsync(
            member => member.GroupId == groupId && member.TelegramUserId == telegramUserId,
            cancellationToken))
        {
            throw new GameException(GameErrorKind.NotFound, GameErrors.NotFound);
        }
    }
}
