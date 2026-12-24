using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Domain.Tests.Games;

public class MatchTests
{
    private static readonly TimeSpan RegularTime = MatchFormat.Default.RegularTime;

    private readonly Evening _evening = new();

    [Fact]
    public void Start_TeamsWithSubstitute_TakesWholeLineup()
    {
        var evening = new Evening(teamCount: 3, playersPerTeam: 6);

        var match = Match.Start(evening.Game, 1, evening.Team(1), evening.Team(2), Evening.StartsAt);

        Assert.Equal(12, match.Players.Count);
    }

    [Fact]
    public void Start_SameTeamTwice_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => Match.Start(_evening.Game, 1, _evening.Team(1), _evening.Team(1), Evening.StartsAt));
    }

    [Fact]
    public void Start_TeamWithoutPlayers_Throws()
    {
        var evening = new Evening(playersPerTeam: 0);

        Assert.Throws<ArgumentException>(
            () => Match.Start(evening.Game, 1, evening.Team(1), evening.Team(2), Evening.StartsAt));
    }

    [Fact]
    public void Start_PlayerMovesToAnotherTeamLater_KeepsMatchLineup()
    {
        var match = StartMatch(2);
        var player = _evening.Player(1);

        _evening.Game.AssignPlayer(player, _evening.Team(2));

        Assert.Equal(MatchSide.First, match.Players.Single(item => item.MemberId == player.Id).Side);
    }

    [Fact]
    public void ScoreGoal_SecondGoalOfOneTeam_FinishesMatch()
    {
        var match = StartMatch(2);

        match.ScoreGoal(_evening.Player(1).Id, Minutes(1));
        match.ScoreGoal(_evening.Player(2).Id, Minutes(2));
        Assert.False(match.IsFinished);
        match.ScoreGoal(_evening.Player(1, 2).Id, Minutes(3));

        Assert.True(match.IsFinished);
        Assert.Equal(new MatchScore(2, 1), match.Score);
        Assert.Equal(Minutes(3), match.Duration);
        Assert.Equal(_evening.Team(1).Id, match.WinnerTeamId);
    }

    [Fact]
    public void ScoreGoal_FinishedMatch_Throws()
    {
        var match = StartMatch(2);
        match.TryFinishByTime(RegularTime);

        Assert.Throws<InvalidOperationException>(() => match.ScoreGoal(_evening.Player(1).Id, Minutes(8)));
    }

    [Fact]
    public void ScoreGoal_PlayerOutsideMatch_Throws()
    {
        var match = StartMatch(2);

        Assert.Throws<ArgumentException>(() => match.ScoreGoal(_evening.Player(3).Id, Minutes(1)));
        Assert.Empty(match.Goals);
    }

    [Fact]
    public void ScoreGoal_AfterRegularTime_Throws()
    {
        var match = StartMatch(2);

        Assert.Throws<InvalidOperationException>(
            () => match.ScoreGoal(_evening.Player(1).Id, RegularTime));
    }

    [Fact]
    public void TryFinishByTime_BeforeSevenMinutes_KeepsPlaying()
    {
        var match = StartMatch(2);

        Assert.False(match.TryFinishByTime(Minutes(6)));
        Assert.False(match.IsFinished);
    }

    [Fact]
    public void TryFinishByTime_OneGoalAhead_LeaderWins()
    {
        var match = StartMatch(2);
        match.ScoreGoal(_evening.Player(2).Id, Minutes(4));

        Assert.True(match.TryFinishByTime(Minutes(7.5)));
        Assert.Equal(_evening.Team(2).Id, match.WinnerTeamId);
        Assert.Equal(RegularTime, match.Duration);
    }

    [Fact]
    public void TryFinishByTime_Tied_EndsInDraw()
    {
        var match = StartMatch(2);

        Assert.True(match.TryFinishByTime(RegularTime));
        Assert.Null(match.WinnerTeamId);
    }

    [Fact]
    public void OpeningMatch_TiedAfterRegularTime_ContinuesUntilNextGoal()
    {
        var match = StartMatch(1);

        Assert.False(match.TryFinishByTime(RegularTime));
        match.ScoreGoal(_evening.Player(2).Id, Minutes(9));

        Assert.True(match.IsFinished);
        Assert.Equal(Minutes(9), match.Duration);
        Assert.Equal(_evening.Team(2).Id, match.WinnerTeamId);
    }

    [Fact]
    public void OpeningMatch_NotTied_FinishesByTime()
    {
        var match = StartMatch(1);
        match.ScoreGoal(_evening.Player(1).Id, Minutes(1));

        Assert.True(match.TryFinishByTime(RegularTime));
    }

    [Fact]
    public void UndoLastGoal_GoalFinishedMatch_ReopensMatch()
    {
        var match = StartMatch(2);
        match.ScoreGoal(_evening.Player(1).Id, Minutes(1));
        match.ScoreGoal(_evening.Player(1).Id, Minutes(2));

        match.UndoLastGoal();

        Assert.False(match.IsFinished);
        Assert.Null(match.Duration);
        Assert.Equal(new MatchScore(1, 0), match.Score);
    }

    [Fact]
    public void UndoLastGoal_MatchFinishedByTime_StaysFinished()
    {
        var match = StartMatch(2);
        match.ScoreGoal(_evening.Player(1).Id, Minutes(1));
        match.TryFinishByTime(RegularTime);

        match.UndoLastGoal();

        Assert.True(match.IsFinished);
        Assert.Null(match.WinnerTeamId);
    }

    [Fact]
    public void UndoLastGoal_OpeningMatchBecomesTied_ReopensMatch()
    {
        var match = StartMatch(1);
        match.ScoreGoal(_evening.Player(1).Id, Minutes(1));
        match.TryFinishByTime(RegularTime);

        match.UndoLastGoal();

        Assert.False(match.IsFinished);
    }

    [Fact]
    public void UndoLastGoal_NoGoals_Throws()
    {
        Assert.Throws<InvalidOperationException>(StartMatch(2).UndoLastGoal);
    }

    [Fact]
    public void RecordPlayed_WithoutDuration_KeepsTimeUnknown()
    {
        var match = RecordMatch(2, Report(goals: [new ReportedGoal(_evening.Player(1).Id)]));

        Assert.True(match.IsFinished);
        Assert.Null(match.Duration);
        Assert.Null(match.StartedAt);
    }

    [Fact]
    public void RecordPlayed_SamePlayerInBothTeams_Throws()
    {
        var report = Report() with { SecondLineup = [.. _evening.Lineup(2), _evening.Player(1)] };

        Assert.Throws<ArgumentException>(() => RecordMatch(2, report));
    }

    [Fact]
    public void RecordPlayed_SamePlayerTwiceInOneTeam_Throws()
    {
        var report = Report() with { FirstLineup = [.. _evening.Lineup(1), _evening.Player(1)] };

        Assert.Throws<ArgumentException>(() => RecordMatch(2, report));
    }

    [Fact]
    public void RecordPlayed_PlayerOfAnotherGroup_Throws()
    {
        var stranger = Member.Create(Guid.NewGuid(), "Stranger", Evening.StartsAt);

        Assert.Throws<ArgumentException>(() => RecordMatch(2, Report() with { FirstLineup = [stranger] }));
    }

    [Fact]
    public void RecordPlayed_OpeningDraw_Throws()
    {
        Assert.Throws<ArgumentException>(() => RecordMatch(1, Report()));
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(2, 2)]
    public void RecordPlayed_ImpossibleScore_Throws(int firstGoals, int secondGoals)
    {
        var goals = Enumerable.Repeat(new ReportedGoal(_evening.Player(1).Id), firstGoals)
            .Concat(Enumerable.Repeat(new ReportedGoal(_evening.Player(2).Id), secondGoals));

        Assert.Throws<ArgumentException>(() => RecordMatch(2, Report([.. goals])));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void RecordPlayed_ImpossibleDuration_Throws(int minutes)
    {
        Assert.Throws<ArgumentException>(() => RecordMatch(2, Report() with { Duration = Minutes(minutes) }));
    }

    [Fact]
    public void Correct_SamePlayerInBothTeams_ThrowsAndKeepsMatch()
    {
        var match = RecordMatch(2, Report(goals: [new ReportedGoal(_evening.Player(1).Id)]));
        var report = Report() with { SecondLineup = [.. _evening.Lineup(2), _evening.Player(1)] };

        Assert.Throws<ArgumentException>(() => match.Correct(report));

        Assert.Equal(10, match.Players.Count);
        Assert.Equal(new MatchScore(1, 0), match.Score);
    }

    [Fact]
    public void Correct_ScorerPlayedForOtherTeam_MovesGoalWithPlayer()
    {
        var scorer = _evening.Player(1);
        var match = RecordMatch(2, Report(goals: [new ReportedGoal(scorer.Id)]));

        match.Correct(new MatchReport(
            [.. _evening.Lineup(1).Skip(1)],
            [.. _evening.Lineup(2).Skip(1), scorer],
            [new ReportedGoal(scorer.Id)]));

        Assert.Equal(_evening.Team(2).Id, match.WinnerTeamId);
    }

    [Fact]
    public void LongMatchWithoutGoalLimit_TwoTeams_EndsInDrawByTime()
    {
        var evening = new Evening(teamCount: 2, format: new MatchFormat(60, null, 5));
        var match = Match.Start(evening.Game, 1, evening.Team(1), evening.Team(2), Evening.StartsAt);

        for (var minute = 1; minute <= 6; minute++)
        {
            match.ScoreGoal(evening.Player(minute % 2 + 1).Id, Minutes(minute * 9));
        }

        Assert.False(match.TryFinishByTime(Minutes(59)));
        Assert.True(match.TryFinishByTime(Minutes(60)));
        Assert.Equal((new MatchScore(3, 3), Minutes(60)), (match.Score, match.Duration));
    }

    [Fact]
    public void Match_FormatOfGameChangesLater_KeepsOwnFormat()
    {
        var match = StartMatch(2);
        _evening.Game.SetOwnFormat(new MatchFormat(10, 5, 5));

        match.ScoreGoal(_evening.Player(1).Id, Minutes(1));
        match.ScoreGoal(_evening.Player(1).Id, Minutes(2));

        Assert.True(match.IsFinished);
    }

    [Fact]
    public void Correct_MatchInProgress_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => StartMatch(2).Correct(Report()));
    }

    private static TimeSpan Minutes(double minutes) => TimeSpan.FromMinutes(minutes);

    private Match StartMatch(int number) =>
        Match.Start(_evening.Game, number, _evening.Team(1), _evening.Team(2), Evening.StartsAt);

    private Match RecordMatch(int number, MatchReport report) =>
        Match.RecordPlayed(_evening.Game, number, _evening.Team(1), _evening.Team(2), report);

    private MatchReport Report(params ReportedGoal[] goals) =>
        new(_evening.Lineup(1), _evening.Lineup(2), goals);
}
