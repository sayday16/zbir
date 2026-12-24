using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Recording;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Games;

public sealed class RecordingService(ZbirDbContext dbContext, TimeProvider timeProvider)
{
    public const int MaxActions = 100;

    public async Task TakeAsync(GameCaller caller, bool takesOver, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var evening = await LockEveningAsync(caller, cancellationToken);
        var activeSession = await dbContext.RecordingSessions.SingleOrDefaultAsync(
            session => session.GameId == caller.GameId && session.EndedAt == null,
            cancellationToken);

        if (activeSession?.MemberId == caller.MemberId)
        {
            return;
        }

        var member = await dbContext.Members.SingleAsync(
            member => member.GroupId == caller.GroupId && member.Id == caller.MemberId,
            cancellationToken);

        if (!evening.CanRecord(member))
        {
            throw new GameException(GameErrorKind.Forbidden, GameErrors.CannotRecord);
        }

        if (activeSession is not null)
        {
            if (!takesOver)
            {
                throw new GameException(GameErrorKind.Conflict, GameErrors.AlreadyRecording);
            }

            activeSession.End(timeProvider.GetUtcNow());
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        dbContext.RecordingSessions.Add(RecordingSession.Start(evening.Game, member, timeProvider.GetUtcNow()));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ActionResult>> SubmitAsync(
        GameCaller caller,
        Guid sessionId,
        IReadOnlyList<RecorderAction> actions,
        CancellationToken cancellationToken)
    {
        if (actions.Count > MaxActions)
        {
            throw new GameException(GameErrorKind.Invalid, GameErrors.TooManyActions);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var evening = await LockEveningAsync(caller, cancellationToken);
        var session = await dbContext.RecordingSessions.SingleOrDefaultAsync(
            session => session.Id == sessionId
                && session.GameId == caller.GameId
                && session.MemberId == caller.MemberId,
            cancellationToken)
            ?? throw new GameException(GameErrorKind.NotFound, GameErrors.RecordingNotFound);
        var actionIds = actions.Select(action => action.Id).ToArray();
        var knownActions = await dbContext.RecordedActions
            .Where(action => action.GameId == caller.GameId && actionIds.Contains(action.Id))
            .ToDictionaryAsync(action => action.Id, cancellationToken);
        var results = new List<ActionResult>();

        foreach (var action in actions)
        {
            var content = action.ToJson();

            if (!knownActions.TryGetValue(action.Id, out var recordedAction))
            {
                var (outcome, reason) = await ApplyAsync(evening, session, action, cancellationToken);
                recordedAction = RecordedAction.Create(
                    action.Id,
                    session,
                    content,
                    outcome,
                    reason,
                    timeProvider.GetUtcNow());

                if (outcome == ActionOutcome.Late && action is FinishByTimeAction)
                {
                    recordedAction.MarkReviewed(timeProvider.GetUtcNow());
                }

                knownActions.Add(action.Id, recordedAction);
                dbContext.RecordedActions.Add(recordedAction);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            results.Add(recordedAction.Content == content
                ? new ActionResult(action.Id, recordedAction.Outcome, recordedAction.Reason)
                : new ActionResult(action.Id, ActionOutcome.Rejected, GameErrors.ActionIdReused));
        }

        await transaction.CommitAsync(cancellationToken);

        return results;
    }

    private async Task<Evening> LockEveningAsync(GameCaller caller, CancellationToken cancellationToken) => new(
        await dbContext.LockGroupAsync(caller.GroupId, cancellationToken),
        await dbContext.LoadGameAsync(caller.GameId, cancellationToken),
        await dbContext.LoadMatchesAsync(caller.GameId, cancellationToken));

    private async Task<(ActionOutcome Outcome, string? Reason)> ApplyAsync(
        Evening evening,
        RecordingSession session,
        RecorderAction action,
        CancellationToken cancellationToken)
    {
        if (!session.IsActive)
        {
            return (ActionOutcome.Late, null);
        }

        try
        {
            switch (action)
            {
                case StartMatchAction start:
                    await StartMatchAsync(evening, start, cancellationToken);
                    break;
                case CancelMatchAction cancel:
                    CancelMatch(evening, cancel);
                    break;
                case ScoreGoalAction goal:
                    ScoreGoal(evening, goal);
                    break;
                case UndoGoalAction undo:
                    GameRules.Apply(evening.FindLatestMatch(undo.MatchId).UndoLastGoal);
                    break;
                case SubstituteAction substitution:
                    Substitute(evening, substitution);
                    break;
                case UndoSubstitutionAction undo:
                    GameRules.Apply(evening.FindLatestMatch(undo.MatchId).UndoLastSubstitution);
                    break;
                case PauseMatchAction pause:
                    GameRules.Apply(() => evening.FindLatestMatch(pause.MatchId).Pause(NotInFuture(pause.PausedAt)));
                    break;
                case ResumeMatchAction resume:
                    GameRules.Apply(() => evening.FindLatestMatch(resume.MatchId).Resume(NotInFuture(resume.ResumedAt)));
                    break;
                case FinishByTimeAction finish:
                    FinishByTime(evening, finish);
                    break;
                case MovePlayerAction move:
                    await MovePlayerAsync(evening, move, cancellationToken);
                    break;
                case HandOverAction handOver:
                    await HandOverAsync(evening, session, handOver, cancellationToken);
                    break;
                default:
                    throw new NotSupportedException(action.GetType().Name);
            }

            return (ActionOutcome.Applied, null);
        }
        catch (GameException exception)
        {
            return (ActionOutcome.Rejected, exception.Code);
        }
    }

    private async Task StartMatchAsync(
        Evening evening,
        StartMatchAction action,
        CancellationToken cancellationToken)
    {
        if (evening.Matches.Any(match => !match.IsFinished))
        {
            throw new GameException(GameErrorKind.Conflict, GameErrors.MatchInProgress);
        }

        if (await dbContext.Matches.AnyAsync(match => match.Id == action.MatchId, cancellationToken))
        {
            throw new GameException(GameErrorKind.Conflict, GameErrors.MatchIdTaken);
        }

        var firstTeam = evening.Game.FindTeam(action.FirstTeamId);
        var secondTeam = evening.Game.FindTeam(action.SecondTeamId);
        var match = GameRules.Apply(() => Match.Start(
            evening.Game,
            evening.Matches.NextNumber(),
            firstTeam,
            secondTeam,
            NotInFuture(action.StartedAt),
            action.MatchId,
            action.BenchMemberIds));
        evening.Matches.Add(match);
        dbContext.Matches.Add(match);
    }

    private DateTimeOffset NotInFuture(DateTimeOffset time)
    {
        var now = timeProvider.GetUtcNow();

        return time < now ? time : now;
    }

    private void CancelMatch(Evening evening, CancelMatchAction action)
    {
        var match = evening.FindLatestMatch(action.MatchId);

        if (match.IsFinished || match.Goals.Count > 0 || match.Substitutions.Count > 0)
        {
            throw new GameException(GameErrorKind.Conflict, GameErrors.RuleViolation);
        }

        evening.Matches.Remove(match);
        dbContext.Matches.Remove(match);
    }

    private static void ScoreGoal(Evening evening, ScoreGoalAction action)
    {
        var match = evening.FindLatestMatch(action.MatchId);
        var elapsed = GameRules.ToElapsed(action.ElapsedMs);
        GameRules.Apply(() => match.ScoreGoal(action.MemberId, elapsed));
    }

    private static void Substitute(Evening evening, SubstituteAction action)
    {
        var match = evening.FindLatestMatch(action.MatchId);
        var elapsed = GameRules.ToElapsed(action.ElapsedMs);
        GameRules.Apply(() => match.Substitute(evening.Game, action.OutMemberId, action.InMemberId, elapsed));
    }

    private static void FinishByTime(Evening evening, FinishByTimeAction action)
    {
        var match = evening.FindLatestMatch(action.MatchId);
        var elapsed = GameRules.ToElapsed(action.ElapsedMs);

        if (!GameRules.Apply(() => match.TryFinishByTime(elapsed)))
        {
            throw new GameException(GameErrorKind.Conflict, GameErrors.RuleViolation);
        }
    }

    private async Task MovePlayerAsync(
        Evening evening,
        MovePlayerAction action,
        CancellationToken cancellationToken)
    {
        var team = evening.Game.FindTeam(action.TeamId);
        var member = await FindMemberAsync(evening, action.MemberId, cancellationToken);

        if (!evening.Game.TryMovePlayer(member, team))
        {
            throw new GameException(GameErrorKind.Conflict, GameErrors.TeamBalance);
        }
    }

    private async Task HandOverAsync(
        Evening evening,
        RecordingSession session,
        HandOverAction action,
        CancellationToken cancellationToken)
    {
        var member = await FindMemberAsync(evening, action.MemberId, cancellationToken);

        if (member.Id == session.MemberId || !evening.CanRecord(member))
        {
            throw new GameException(GameErrorKind.Invalid, GameErrors.CannotRecord);
        }

        var now = timeProvider.GetUtcNow();
        session.End(now);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.RecordingSessions.Add(RecordingSession.Start(evening.Game, member, now));
    }

    private async Task<Member> FindMemberAsync(
        Evening evening,
        Guid memberId,
        CancellationToken cancellationToken) =>
        (await dbContext.LoadMembersAsync(evening.Game.GroupId, [memberId], cancellationToken))[memberId];

    private sealed record Evening(Group Group, Game Game, List<Match> Matches)
    {
        public bool CanRecord(Member member) => RecorderEligibility.CanRecord(member, Group, Game, Matches);

        public Match FindLatestMatch(Guid matchId) =>
            Matches.SingleOrDefault(match => match.Id == matchId) is not { } match
                ? throw new GameException(GameErrorKind.NotFound, GameErrors.MatchNotFound)
                : match == Matches[^1]
                    ? match
                    : throw new GameException(GameErrorKind.Conflict, GameErrors.NotLatestMatch);
    }
}
