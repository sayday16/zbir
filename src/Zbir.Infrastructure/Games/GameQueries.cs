using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Polls;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Games;

internal static class GameQueries
{
    public static Task<Game> LoadGameAsync(
        this ZbirDbContext dbContext,
        Guid gameId,
        CancellationToken cancellationToken) =>
        dbContext.Games
            .Include(game => game.Attendances)
            .Include(game => game.Teams)
            .Include(game => game.Players)
            .AsSplitQuery()
            .SingleAsync(game => game.Id == gameId, cancellationToken);

    public static IQueryable<PollVote> VotesOf(this ZbirDbContext dbContext, Guid groupId, Guid gameId) =>
        dbContext.PollVotes.Where(vote => dbContext.GamePolls.Any(
            poll => poll.Id == vote.GamePollId && poll.GroupId == groupId && poll.GameId == gameId));

    public static Task<List<Match>> LoadMatchesAsync(
        this ZbirDbContext dbContext,
        Guid gameId,
        CancellationToken cancellationToken) =>
        dbContext.Matches
            .Include(match => match.Players)
            .Include(match => match.Goals)
            .Include(match => match.Substitutions)
            .Where(match => match.GameId == gameId)
            .OrderBy(match => match.Number)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    public static async Task<IReadOnlyDictionary<Guid, Member>> LoadMembersAsync(
        this ZbirDbContext dbContext,
        Guid groupId,
        IReadOnlyCollection<Guid> memberIds,
        CancellationToken cancellationToken)
    {
        var members = await dbContext.Members
            .Where(member => member.GroupId == groupId && memberIds.Contains(member.Id))
            .ToDictionaryAsync(member => member.Id, cancellationToken);

        return memberIds.All(members.ContainsKey)
            ? members
            : throw new GameException(GameErrorKind.Invalid, GameErrors.MemberNotFound);
    }
}
