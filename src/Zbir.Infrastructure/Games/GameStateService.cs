using System.Data;
using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Recording;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Voting;

namespace Zbir.Infrastructure.Games;

public sealed class GameStateService(
    ZbirDbContext dbContext,
    PlayerVoteService votes,
    TimeProvider timeProvider)
{
    public async Task<GameState> GetAsync(GameCaller caller, CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            cancellationToken);
        var game = await dbContext.LoadGameAsync(caller.GameId, cancellationToken);
        var matches = await dbContext.LoadMatchesAsync(caller.GameId, cancellationToken);
        var group = await dbContext.Groups.SingleAsync(group => group.Id == game.GroupId, cancellationToken);
        var me = await dbContext.Members.SingleAsync(member => member.Id == caller.MemberId, cancellationToken);
        var attendedIds = game.Attendances.Select(attendance => attendance.MemberId).ToHashSet();

        return new GameState(
            game.Id,
            game.GroupId,
            game.StartsAt,
            timeProvider.GetUtcNow(),
            caller.MemberId,
            caller.IsOrganizer,
            MatchFormatState.From(game.Format),
            game.Teams.Count > 0 ? game.Teams.Count : group.TeamCount,
            await GetMembersAsync(group, game, matches, attendedIds, cancellationToken),
            GetTeams(game),
            [.. matches.Select(GetMatch)],
            GetNextPair(game, matches),
            await GetRecordingAsync(caller, cancellationToken),
            RecorderEligibility.CanRecord(me, group, game, matches),
            caller.IsOrganizer ? await CountLateActionsAsync(caller, cancellationToken) : 0,
            await GetPreviousLineupsAsync(game, cancellationToken),
            await votes.GetStateAsync(game, caller.MemberId, cancellationToken));
    }

    private async Task<RecordingState?> GetRecordingAsync(
        GameCaller caller,
        CancellationToken cancellationToken)
    {
        var session = await dbContext.RecordingSessions.SingleOrDefaultAsync(
            session => session.GameId == caller.GameId && session.EndedAt == null,
            cancellationToken);

        if (session is null)
        {
            return null;
        }

        var lastActionAt = await dbContext.RecordedActions
            .Where(action => action.GameId == caller.GameId && action.SessionId == session.Id)
            .MaxAsync(action => (DateTimeOffset?)action.ReceivedAt, cancellationToken);

        return new RecordingState(
            session.MemberId,
            session.StartedAt,
            lastActionAt,
            session.MemberId == caller.MemberId ? session.Id : null);
    }

    private Task<int> CountLateActionsAsync(GameCaller caller, CancellationToken cancellationToken) =>
        dbContext.RecordedActions.CountAsync(
            action => action.GameId == caller.GameId
                && action.Outcome == ActionOutcome.Late
                && action.ReviewedAt == null,
            cancellationToken);

    private async Task<IReadOnlyList<GameMemberState>> GetMembersAsync(
        Group group,
        Game game,
        IReadOnlyCollection<Match> matches,
        HashSet<Guid> attendedIds,
        CancellationToken cancellationToken)
    {
        var members = await dbContext.Members.AsNoTracking()
            .Where(member => member.GroupId == game.GroupId)
            .OrderBy(member => member.DisplayName)
            .ToListAsync(cancellationToken);
        var votes = await dbContext.PollVotes
            .Where(vote => dbContext.GamePolls.Any(
                poll => poll.Id == vote.GamePollId && poll.GroupId == game.GroupId && poll.GameId == game.Id))
            .ToDictionaryAsync(vote => vote.TelegramUserId, vote => vote.WillCome, cancellationToken);

        return
        [
            .. members.Select(member => new GameMemberState(
                member.Id,
                member.DisplayName,
                member.TelegramUserId is { } userId && votes.TryGetValue(userId, out var willCome) ? willCome : null,
                attendedIds.Contains(member.Id),
                RecorderEligibility.CanRecord(member, group, game, matches)))
        ];
    }

    private async Task<IReadOnlyList<IReadOnlyList<Guid>>> GetPreviousLineupsAsync(
        Game game,
        CancellationToken cancellationToken)
    {
        var previousGame = await dbContext.Games.AsNoTracking()
            .Include(previous => previous.Teams)
            .Include(previous => previous.Players)
            .Where(previous => previous.GroupId == game.GroupId
                && previous.StartsAt < game.StartsAt
                && previous.Players.Any())
            .OrderByDescending(previous => previous.StartsAt)
            .ThenBy(previous => previous.Id)
            .AsSplitQuery()
            .FirstOrDefaultAsync(cancellationToken);

        return previousGame is null ? [] : [.. GetTeams(previousGame).Select(team => team.MemberIds)];
    }

    private static IReadOnlyList<TeamState> GetTeams(Game game) =>
    [
        .. game.Teams
            .OrderBy(team => team.Number)
            .Select(team => new TeamState(
                team.Id,
                team.Number,
                [.. game.Players.Where(player => player.TeamId == team.Id).Select(player => player.MemberId)]))
    ];

    private static TeamPair? GetNextPair(Game game, IReadOnlyCollection<Match> matches) =>
        matches.All(match => match.IsFinished) && TeamRotation.NextPair(game.Teams, matches) is var (first, second)
            ? new TeamPair(first.Id, second.Id)
            : null;

    private static MatchState GetMatch(Match match) => new(
        match.Id,
        match.Number,
        match.FirstTeamId,
        match.SecondTeamId,
        GetLineup(match, MatchSide.First),
        GetLineup(match, MatchSide.Second),
        [
            .. match.Goals
                .OrderBy(goal => goal.Elapsed)
                .Select(goal => new GoalState(goal.MemberId, ToMilliseconds(goal.Elapsed)))
        ],
        match.Score.First,
        match.Score.Second,
        match.StartedAt,
        ToMilliseconds(match.Duration),
        match.IsFinished,
        match.WinnerTeamId,
        MatchFormatState.From(match.Format),
        match.MustHaveWinner,
        [.. match.Players.Where(player => player.StartsOnBench).Select(player => player.MemberId)],
        [.. match.Players.Where(player => player.IsGuest).Select(player => player.MemberId)],
        [
            .. match.Substitutions
                .OrderBy(substitution => substitution.Elapsed)
                .Select(substitution => new SubstitutionState(
                    substitution.OutMemberId,
                    substitution.InMemberId,
                    (long)substitution.Elapsed.TotalMilliseconds))
        ],
        match.PausedAt,
        (long)match.PausedTime.TotalMilliseconds);

    private static IReadOnlyList<Guid> GetLineup(Match match, MatchSide side) =>
        [.. match.Players.Where(player => player.Side == side).Select(player => player.MemberId)];

    private static long? ToMilliseconds(TimeSpan? time) => (long?)time?.TotalMilliseconds;
}
