using System.Net;
using Microsoft.EntityFrameworkCore;
using Zbir.Api.MiniApp;
using Zbir.Domain.Groups;
using Zbir.Domain.Recording;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class RecordingTests(ApiFixture api) : IAsyncLifetime
{
    private readonly GameEvening _evening = new(api);
    private readonly Guid _matchId = Guid.NewGuid();

    public Task InitializeAsync() => _evening.StartAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Submit_WholeMatch_FinishesItAndSuggestsNextPair()
    {
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);

        var response = await SubmitAsync(recorder, sessionId, StartMatch(), Goal(1, 1), Goal(2, 2), Goal(1, 3));

        Assert.All(response.Results, result => Assert.Equal(ActionOutcome.Applied, result.Outcome));
        var match = Assert.Single(response.State.Matches);
        Assert.Equal((2, 1, 180_000), (match.FirstScore, match.SecondScore, match.DurationMs));
        Assert.Equal(_evening.TeamId(1), match.WinnerTeamId);
        Assert.Equal(new TeamPair(_evening.TeamId(1), _evening.TeamId(3)), response.State.NextPair);
    }

    [Fact]
    public async Task Submit_SameActionsRepeatedAndConcurrent_CountsOnce()
    {
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);
        RecorderAction[] actions = [StartMatch(), Goal(1, 1), Goal(1, 1), Goal(2, 2)];

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => SubmitAsync(recorder, sessionId, actions)));

        Assert.All(responses, response =>
        {
            Assert.Equal(responses[0].Results, response.Results);
            Assert.Equal(2, Assert.Single(response.State.Matches).Goals.Count);
        });
        Assert.Equal(
            [ActionOutcome.Applied, ActionOutcome.Applied, ActionOutcome.Rejected, ActionOutcome.Applied],
            responses[0].Results.Select(result => result.Outcome));
    }

    [Fact]
    public async Task Submit_SameIdForAnotherAction_IsRejected()
    {
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);
        var goal = Goal(1, 1);

        var response = await SubmitAsync(
            recorder,
            sessionId,
            StartMatch(),
            goal,
            goal with { MemberId = _evening.Player(2).Id });

        Assert.Equal(GameErrors.ActionIdReused, response.Results[2].Reason);
        Assert.Equal((1, 0), ScoreOf(response));
    }

    [Fact]
    public async Task Submit_ActionsAgainstRules_AreRejectedAndOthersApplied()
    {
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);

        var response = await SubmitAsync(
            recorder,
            sessionId,
            Goal(1, 1),
            StartMatch(),
            StartMatch() with { MatchId = Guid.NewGuid() },
            Goal(3, 1),
            new ScoreGoalAction(Guid.NewGuid(), _matchId, _evening.Player(1).Id, -1),
            new FinishByTimeAction(Guid.NewGuid(), _matchId, 420_000),
            new MovePlayerAction(Guid.NewGuid(), Guid.NewGuid(), _evening.TeamId(1)),
            Goal(1, 2));

        Assert.Equal(
            [
                GameErrors.MatchNotFound,
                null,
                GameErrors.MatchInProgress,
                GameErrors.RuleViolation,
                GameErrors.TimeOutOfRange,
                GameErrors.RuleViolation,
                GameErrors.MemberNotFound,
                null
            ],
            response.Results.Select(result => result.Reason));
        Assert.Equal((1, 0), ScoreOf(response));
    }

    [Fact]
    public async Task Submit_UndoAndCancel_RestoreGame()
    {
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);
        var undo = new UndoGoalAction(Guid.NewGuid(), _matchId);

        var reopened = await SubmitAsync(recorder, sessionId, StartMatch(), Goal(1, 1), Goal(1, 2), undo);
        Assert.False(Assert.Single(reopened.State.Matches).IsFinished);

        var cancelled = await SubmitAsync(
            recorder,
            sessionId,
            new CancelMatchAction(Guid.NewGuid(), _matchId),
            undo with { Id = Guid.NewGuid() },
            new CancelMatchAction(Guid.NewGuid(), _matchId));

        Assert.Equal(
            [ActionOutcome.Rejected, ActionOutcome.Applied, ActionOutcome.Applied],
            cancelled.Results.Select(result => result.Outcome));
        Assert.Empty(cancelled.State.Matches);
    }

    [Fact]
    public async Task Submit_PreviousMatch_CannotBeUndone()
    {
        var recorder = _evening.Scenario.Organizer;
        var sessionId = await TakeAsync(recorder);
        var nextMatch = new StartMatchAction(
            Guid.NewGuid(),
            Guid.NewGuid(),
            _evening.TeamId(1),
            _evening.TeamId(3),
            ApiFixture.Now);

        var response = await SubmitAsync(
            recorder,
            sessionId,
            StartMatch(),
            Goal(1, 1),
            Goal(1, 2),
            nextMatch,
            new UndoGoalAction(Guid.NewGuid(), _matchId));

        Assert.Equal(GameErrors.NotLatestMatch, response.Results[^1].Reason);
        Assert.Equal([true, false], response.State.Matches.Select(match => match.IsFinished));
    }

    [Fact]
    public async Task Submit_MovedPlayer_PlaysForNewTeamFromNextMatch()
    {
        var recorder = _evening.Scenario.Organizer;
        var sessionId = await TakeAsync(recorder);

        var response = await SubmitAsync(
            recorder,
            sessionId,
            StartMatch(),
            new MovePlayerAction(Guid.NewGuid(), _evening.Player(1).Id, _evening.TeamId(3)));

        Assert.Contains(_evening.Player(1).Id, response.State.Matches[0].FirstLineup);
        Assert.Contains(_evening.Player(1).Id, response.State.Teams[2].MemberIds);
    }

    [Fact]
    public async Task Submit_Substitution_IsStoredAndUndone()
    {
        await UseOnePlayerOnFieldAsync();
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);
        var start = StartMatch() with { BenchMemberIds = [_evening.Player(1, 2).Id, _evening.Player(2, 2).Id] };
        var substitution = Substitute(1);

        var response = await SubmitAsync(
            recorder,
            sessionId,
            start,
            Goal(1, 1) with { MemberId = _evening.Player(1, 2).Id },
            substitution,
            Goal(1, 3),
            new CancelMatchAction(Guid.NewGuid(), _matchId));
        var repeated = await SubmitAsync(recorder, sessionId, start, substitution);

        Assert.Equal(
            [null, GameErrors.RuleViolation, null, GameErrors.RuleViolation, GameErrors.RuleViolation],
            response.Results.Select(result => result.Reason));
        Assert.All(repeated.Results, result => Assert.Equal(ActionOutcome.Applied, result.Outcome));
        var match = Assert.Single(repeated.State.Matches);
        Assert.Equal(start.BenchMemberIds!.ToHashSet(), match.BenchMemberIds.ToHashSet());
        Assert.Equal(
            [new SubstitutionState(_evening.Player(1, 1).Id, _evening.Player(1, 2).Id, 120_000)],
            match.Substitutions);

        var undone = await SubmitAsync(
            recorder,
            sessionId,
            new UndoSubstitutionAction(Guid.NewGuid(), _matchId),
            Goal(1, 3));

        Assert.Empty(undone.State.Matches[0].Substitutions);
        Assert.Equal((1, 0), ScoreOf(undone));
    }

    [Fact]
    public async Task Submit_GuestFromSittingTeam_EntersAndLeavesWithUndo()
    {
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);
        var guest = _evening.Player(3, 2).Id;
        var enter = Substitute(1) with { InMemberId = guest };

        var entered = await SubmitAsync(recorder, sessionId, StartMatch(), enter);

        Assert.All(entered.Results, result => Assert.Equal(ActionOutcome.Applied, result.Outcome));
        Assert.Equal([guest], entered.State.Matches[0].GuestMemberIds);
        Assert.Contains(guest, entered.State.Matches[0].FirstLineup);
        Assert.Contains(guest, entered.State.Teams[2].MemberIds);

        var undone = await SubmitAsync(
            recorder,
            sessionId,
            new UndoSubstitutionAction(Guid.NewGuid(), _matchId),
            enter with { Id = Guid.NewGuid(), OutMemberId = _evening.Player(2).Id },
            Goal(1, 3) with { MemberId = guest });

        Assert.All(undone.Results, result => Assert.Equal(ActionOutcome.Applied, result.Outcome));
        Assert.DoesNotContain(guest, undone.State.Matches[0].FirstLineup);
        Assert.Contains(guest, undone.State.Matches[0].SecondLineup);
        Assert.Equal((0, 1), ScoreOf(undone));
    }

    [Fact]
    public async Task Correct_WithoutGuest_RemovesGuestAndSubstitution()
    {
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);
        await SubmitAsync(
            recorder,
            sessionId,
            StartMatch(),
            Goal(1, 1),
            Substitute(1) with { InMemberId = _evening.Player(3, 2).Id },
            new FinishByTimeAction(Guid.NewGuid(), _matchId, 420_000));

        var state = await _evening.Scenario.SendAsync(
            _evening.Scenario.Organizer,
            HttpMethod.Put,
            $"{_evening.Path}/matches/{_matchId}",
            new MatchReportInput(_evening.Lineup(1), _evening.Lineup(2), [new GoalInput(_evening.Player(1).Id, 60_000)], 420_000));

        var match = Assert.Single(state.Matches);
        Assert.True(match.IsFinished);
        Assert.Empty(match.Substitutions);
        Assert.Empty(match.GuestMemberIds);
        Assert.Equal(_evening.Lineup(1).ToHashSet(), match.FirstLineup.ToHashSet());
    }

    [Fact]
    public async Task Submit_Pause_BlocksGoalsUntilResumed()
    {
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);
        var startedAt = StartMatch().StartedAt.AddMinutes(-1);
        var start = StartMatch() with { StartedAt = startedAt };

        var paused = await SubmitAsync(
            recorder,
            sessionId,
            start,
            new PauseMatchAction(Guid.NewGuid(), _matchId, startedAt.AddSeconds(10)),
            Goal(1, 1));

        Assert.Equal([null, null, GameErrors.RuleViolation], paused.Results.Select(result => result.Reason));
        Assert.Equal(startedAt.AddSeconds(10), paused.State.Matches[0].PausedAt);

        var resumed = await SubmitAsync(
            recorder,
            sessionId,
            new ResumeMatchAction(Guid.NewGuid(), _matchId, startedAt.AddSeconds(25)),
            Goal(1, 1));

        Assert.All(resumed.Results, result => Assert.Equal(ActionOutcome.Applied, result.Outcome));
        Assert.Null(resumed.State.Matches[0].PausedAt);
        Assert.Equal(15_000, resumed.State.Matches[0].PausedMs);
    }

    [Fact]
    public async Task Correct_MatchWithSubstitution_KeepsSameTime()
    {
        await UseOnePlayerOnFieldAsync();
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);
        Guid[] bench = [_evening.Player(1, 2).Id, _evening.Player(2, 2).Id];
        await SubmitAsync(
            recorder,
            sessionId,
            StartMatch() with { BenchMemberIds = bench },
            Goal(1, 1),
            Substitute(1),
            new FinishByTimeAction(Guid.NewGuid(), _matchId, 420_000));

        var state = await _evening.Scenario.SendAsync(
            _evening.Scenario.Organizer,
            HttpMethod.Put,
            $"{_evening.Path}/matches/{_matchId}",
            new MatchReportInput(
                _evening.Lineup(1),
                _evening.Lineup(2),
                [],
                300_000,
                [_evening.Player(1, 1).Id, _evening.Player(2, 2).Id],
                [new SubstitutionInput(_evening.Player(1, 2).Id, _evening.Player(1, 1).Id, 120_000)]) with
            {
                Goals = [new GoalInput(_evening.Player(1, 1).Id, 180_000)]
            });

        var match = Assert.Single(state.Matches);
        Assert.Equal(300_000, match.DurationMs);
        Assert.Equal(
            [new SubstitutionState(_evening.Player(1, 2).Id, _evening.Player(1, 1).Id, 120_000)],
            match.Substitutions);
    }

    [Fact]
    public async Task Submit_MoveThatEmptiesTeam_IsRejected()
    {
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);

        var response = await SubmitAsync(
            recorder,
            sessionId,
            new MovePlayerAction(Guid.NewGuid(), _evening.Player(1, 1).Id, _evening.TeamId(2)),
            new MovePlayerAction(Guid.NewGuid(), _evening.Player(1, 2).Id, _evening.TeamId(2)));

        Assert.Equal([null, GameErrors.TeamBalance], response.Results.Select(result => result.Reason));
        Assert.Equal([_evening.Player(1, 2).Id], response.State.Teams[0].MemberIds);
    }

    [Fact]
    public async Task Submit_PhoneClockAhead_UsesServerTime()
    {
        var recorder = _evening.Player(3);
        var sessionId = await TakeAsync(recorder);

        var response = await SubmitAsync(
            recorder,
            sessionId,
            StartMatch() with { StartedAt = ApiFixture.Now.AddHours(3) });

        Assert.Equal(ApiFixture.Now, response.State.Matches[0].StartedAt);
    }

    [Fact]
    public async Task Take_PlayerOnField_IsForbidden()
    {
        Assert.False((await _evening.GetStateAsync(_evening.Player(1))).CanRecord);
        await AssertTakeErrorAsync(HttpStatusCode.Forbidden, GameErrors.CannotRecord, _evening.Player(1), true);
    }

    [Fact]
    public async Task Take_TwoPlayersAtOnce_OnlyOneRecords()
    {
        var responses = await Task.WhenAll(new[] { _evening.Player(3, 1), _evening.Player(3, 2) }
            .Select(player => _evening.Scenario.SendRawAsync(
                player,
                HttpMethod.Post,
                $"{_evening.Path}/recording",
                new { })));

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Conflict],
            responses.Select(response => response.StatusCode).Order());
    }

    [Fact]
    public async Task Take_SamePlayerAgain_KeepsSession()
    {
        Assert.Equal(await TakeAsync(_evening.Player(3)), await TakeAsync(_evening.Player(3)));
    }

    [Fact]
    public async Task Take_AfterWarning_MakesOldActionsLate()
    {
        var oldRecorder = _evening.Player(3, 1);
        var newRecorder = _evening.Player(3, 2);
        var oldSessionId = await TakeAsync(oldRecorder);
        var start = StartMatch();
        await SubmitAsync(oldRecorder, oldSessionId, start);
        await AssertTakeErrorAsync(HttpStatusCode.Conflict, GameErrors.AlreadyRecording, newRecorder, false);

        var newSessionId = await TakeAsync(newRecorder, takesOver: true);
        await SubmitAsync(newRecorder, newSessionId, Goal(1, 1));
        var late = await SubmitAsync(oldRecorder, oldSessionId, start, Goal(1, 2));

        Assert.Equal(
            [ActionOutcome.Applied, ActionOutcome.Late],
            late.Results.Select(result => result.Outcome));
        Assert.Equal((1, 0), ScoreOf(late));
        Assert.Equal(newRecorder.Id, late.State.Recording?.MemberId);
        Assert.Null(late.State.Recording?.MySessionId);
    }

    [Fact]
    public async Task LateAction_ReviewedByOrganizer_LeavesList()
    {
        var oldRecorder = _evening.Player(3, 1);
        var sessionId = await TakeAsync(oldRecorder);
        await TakeAsync(_evening.Player(3, 2), takesOver: true);
        var late = StartMatch();
        await SubmitAsync(oldRecorder, sessionId, late);
        var organizer = _evening.Scenario.Organizer;

        var actions = await _evening.Scenario.SendAsync<LateAction[]>(organizer, HttpMethod.Get, LatePath);
        Assert.Equal([new LateAction(oldRecorder.Id, ApiFixture.Now, late)], actions);
        Assert.Equal(1, (await _evening.GetStateAsync(organizer)).LateActionCount);
        Assert.Equal(0, (await _evening.GetStateAsync(oldRecorder)).LateActionCount);

        var state = await _evening.Scenario.SendAsync(organizer, HttpMethod.Post, $"{LatePath}/{late.Id}/review");

        Assert.Equal(0, state.LateActionCount);
        Assert.Empty(await _evening.Scenario.SendAsync<LateAction[]>(organizer, HttpMethod.Get, LatePath));
    }

    [Fact]
    public async Task LateFinishByTime_NeedsNoReview()
    {
        var oldRecorder = _evening.Player(3);
        var organizer = _evening.Scenario.Organizer;
        var sessionId = await TakeAsync(oldRecorder);
        await SubmitAsync(oldRecorder, sessionId, StartMatch(), Goal(1, 1));
        await TakeAsync(organizer, takesOver: true);

        var late = await SubmitAsync(
            oldRecorder,
            sessionId,
            new FinishByTimeAction(Guid.NewGuid(), _matchId, 420_000));

        Assert.Equal(ActionOutcome.Late, Assert.Single(late.Results).Outcome);
        Assert.False(Assert.Single(late.State.Matches).IsFinished);
        Assert.Equal(0, (await _evening.GetStateAsync(organizer)).LateActionCount);
        Assert.Empty(await _evening.Scenario.SendAsync<LateAction[]>(organizer, HttpMethod.Get, LatePath));
    }

    [Fact]
    public async Task LateActions_NotOrganizer_IsForbidden()
    {
        await _evening.Scenario.AssertErrorAsync(
            HttpStatusCode.Forbidden,
            GameErrors.OrganizerOnly,
            _evening.Player(3),
            HttpMethod.Get,
            LatePath);
        await _evening.Scenario.AssertErrorAsync(
            HttpStatusCode.Forbidden,
            GameErrors.OrganizerOnly,
            _evening.Player(3),
            HttpMethod.Post,
            $"{LatePath}/{Guid.NewGuid()}/review");
    }

    [Fact]
    public async Task HandOver_ToSittingPlayer_EndsOldSession()
    {
        var oldRecorder = _evening.Player(3);
        var newRecorder = _evening.Player(2);
        var oldSessionId = await TakeAsync(oldRecorder);
        var handOver = new HandOverAction(Guid.NewGuid(), newRecorder.Id);

        var response = await SubmitAsync(
            oldRecorder,
            oldSessionId,
            StartMatch(),
            handOver with { Id = Guid.NewGuid() },
            Goal(1, 1),
            Goal(1, 2),
            handOver,
            new UndoGoalAction(Guid.NewGuid(), _matchId));

        Assert.Equal(GameErrors.CannotRecord, response.Results[1].Reason);
        Assert.Equal(
            [ActionOutcome.Applied, ActionOutcome.Late],
            response.Results.TakeLast(2).Select(result => result.Outcome));
        var state = await _evening.GetStateAsync(newRecorder);
        Assert.NotNull(state.Recording?.MySessionId);
        Assert.True(state.Matches[0].IsFinished);
    }

    [Fact]
    public async Task Submit_SessionOfAnotherPlayer_IsNotFound()
    {
        var sessionId = await TakeAsync(_evening.Player(3));

        await _evening.Scenario.AssertErrorAsync(
            HttpStatusCode.NotFound,
            GameErrors.RecordingNotFound,
            _evening.Scenario.Organizer,
            HttpMethod.Post,
            ActionsPath(sessionId),
            new { actions = Array.Empty<object>() });
    }

    [Fact]
    public async Task Submit_TooManyActions_SavesNothing()
    {
        var sessionId = await TakeAsync(_evening.Player(3));

        await _evening.Scenario.AssertErrorAsync(
            HttpStatusCode.BadRequest,
            GameErrors.TooManyActions,
            _evening.Player(3),
            HttpMethod.Post,
            ActionsPath(sessionId),
            CreateBody([.. Enumerable.Range(0, RecordingService.MaxActions + 1).Select(_ => StartMatch())]));

        Assert.False(await _evening.Scenario.QueryAsync(
            dbContext => dbContext.RecordedActions.AnyAsync(action => action.GameId == _evening.GameId)));
    }

    private Task UseOnePlayerOnFieldAsync() => _evening.Scenario.SendAsync(
        _evening.Scenario.Organizer,
        HttpMethod.Put,
        $"{_evening.Path}/format",
        new MatchFormatState(7, 2, 1));

    private SubstituteAction Substitute(int team) => new(
        Guid.NewGuid(),
        _matchId,
        _evening.Player(team, 1).Id,
        _evening.Player(team, 2).Id,
        120_000);

    private string LatePath => $"{_evening.Path}/late-actions";

    private StartMatchAction StartMatch() =>
        new(Guid.NewGuid(), _matchId, _evening.TeamId(1), _evening.TeamId(2), ApiFixture.Now);

    private ScoreGoalAction Goal(int team, int minute) =>
        new(Guid.NewGuid(), _matchId, _evening.Player(team).Id, minute * 60_000);

    private async Task<Guid> TakeAsync(Member member, bool takesOver = false)
    {
        var state = await _evening.Scenario.SendAsync(
            member,
            HttpMethod.Post,
            $"{_evening.Path}/recording",
            new { takesOver });

        return state.Recording!.MySessionId!.Value;
    }

    private Task<ActionsResponse> SubmitAsync(Member member, Guid sessionId, params RecorderAction[] actions) =>
        _evening.Scenario.SendAsync<ActionsResponse>(
            member,
            HttpMethod.Post,
            ActionsPath(sessionId),
            CreateBody(actions));

    private Task AssertTakeErrorAsync(HttpStatusCode status, string code, Member member, bool takesOver) =>
        _evening.Scenario.AssertErrorAsync(
            status,
            code,
            member,
            HttpMethod.Post,
            $"{_evening.Path}/recording",
            new { takesOver });

    private string ActionsPath(Guid sessionId) => $"{_evening.Path}/recording/{sessionId}/actions";

    private static object CreateBody(IReadOnlyList<RecorderAction> actions) => new { actions };

    private static (int First, int Second) ScoreOf(ActionsResponse response) =>
        (response.State.Matches[0].FirstScore, response.State.Matches[0].SecondScore);
}
