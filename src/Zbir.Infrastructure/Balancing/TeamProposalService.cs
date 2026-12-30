using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Balancing;
using Zbir.Domain.Games;
using Zbir.Infrastructure.Games;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Statistics;

namespace Zbir.Infrastructure.Balancing;

public sealed class TeamProposalService(ZbirDbContext dbContext, StatisticsService statistics)
{
    public async Task<TeamProposal> ProposeAsync(
        GameCaller caller,
        IReadOnlyList<IReadOnlyList<Guid>> currentLineups,
        CancellationToken cancellationToken)
    {
        caller.EnsureOrganizer();
        Guid[] chosenIds = [.. currentLineups.SelectMany(lineup => lineup)];
        var teamCount = currentLineups.Count;

        if (teamCount is < Game.MinTeams or > Game.MaxTeams)
        {
            throw new GameException(GameErrorKind.Invalid, GameErrors.TeamCount);
        }

        if (chosenIds.Distinct().Count() != chosenIds.Length)
        {
            throw new GameException(GameErrorKind.Invalid, GameErrors.PlayerInTwoTeams);
        }

        await dbContext.LoadMembersAsync(caller.GroupId, chosenIds, cancellationToken);

        if (await dbContext.Matches.AnyAsync(match => match.GameId == caller.GameId, cancellationToken))
        {
            throw new GameException(GameErrorKind.Conflict, GameErrors.ProposalLocked);
        }

        var playerIds = await dbContext.Members
            .Where(member => member.GroupId == caller.GroupId
                && dbContext.VotesOf(caller.GroupId, caller.GameId).Any(
                    vote => vote.WillCome && vote.TelegramUserId == member.TelegramUserId))
            .Select(member => member.Id)
            .ToListAsync(cancellationToken);
        var players = playerIds.Union(chosenIds).ToHashSet();

        if (players.Count < teamCount)
        {
            throw new GameException(GameErrorKind.Invalid, GameErrors.TooFewPlayers);
        }

        var rows = await statistics.GetPlayersAsync(caller.GroupId, cancellationToken);
        var strengths = PlayerStrength
            .Calculate([.. rows.Select(row => new PlayerRecord(row.MemberId, row.Matches, row.Wins, row.Goals))])
            .Where(strength => players.Contains(strength.Key))
            .ToDictionary();

        return new TeamProposal(TeamBalancer.Propose(strengths, teamCount, currentLineups, Random.Shared));
    }
}
