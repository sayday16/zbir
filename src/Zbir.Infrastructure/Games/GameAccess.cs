using Microsoft.EntityFrameworkCore;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Games;

public sealed class GameAccess(ZbirDbContext dbContext)
{
    private const int ShownGames = 20;

    public async Task<IReadOnlyList<GroupSummary>> GetGroupsAsync(
        long telegramUserId,
        CancellationToken cancellationToken) =>
        await dbContext.Groups
            .Where(group => dbContext.Members.Any(
                member => member.GroupId == group.Id && member.TelegramUserId == telegramUserId))
            .OrderBy(group => group.CreatedAt)
            .Select(group => new GroupSummary(
                group.Id,
                group.Name,
                group.OrganizerTelegramId == telegramUserId,
                new MatchFormatState(group.Format.Minutes, group.Format.GoalLimit, group.Format.PlayersOnField),
                group.TeamCount))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<GameSummary>> GetGamesAsync(
        long telegramUserId,
        Guid groupId,
        CancellationToken cancellationToken)
    {
        if (!await dbContext.Members.AnyAsync(
            member => member.GroupId == groupId && member.TelegramUserId == telegramUserId,
            cancellationToken))
        {
            throw new GameException(GameErrorKind.NotFound, GameErrors.NotFound);
        }

        return await dbContext.Games
            .Where(game => game.GroupId == groupId)
            .OrderByDescending(game => game.StartsAt)
            .Take(ShownGames)
            .Select(game => new GameSummary(game.Id, game.StartsAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<GameCaller> GetCallerAsync(
        long telegramUserId,
        Guid gameId,
        CancellationToken cancellationToken) =>
        await (
            from game in dbContext.Games
            join groupOfGame in dbContext.Groups on game.GroupId equals groupOfGame.Id
            join member in dbContext.Members on game.GroupId equals member.GroupId
            where game.Id == gameId && member.TelegramUserId == telegramUserId
            select new GameCaller(
                game.Id,
                game.GroupId,
                member.Id,
                groupOfGame.OrganizerTelegramId == telegramUserId))
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new GameException(GameErrorKind.NotFound, GameErrors.NotFound);
}
