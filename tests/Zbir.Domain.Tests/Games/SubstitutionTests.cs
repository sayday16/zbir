using Zbir.Domain.Games;
using Zbir.Domain.Statistics;

namespace Zbir.Domain.Tests.Games;

public class SubstitutionTests
{
    private readonly Evening _evening = new(teamCount: 3, playersPerTeam: 6);

    private Guid Starter => _evening.Player(1).Id;

    private Guid Spare => _evening.Player(1, 6).Id;

    [Fact]
    public void Substitute_PlayersChangeTwice_CountsOnlyTimeOnField()
    {
        var match = StartMatch();

        match.Substitute(_evening.Game, Starter, Spare, Minutes(2));
        match.Substitute(_evening.Game, Spare, Starter, Minutes(5));
        match.TryFinishByTime(Minutes(7));

        Assert.Equal(Minutes(4), match.PlayTimeOf(Starter));
        Assert.Equal(Minutes(3), match.PlayTimeOf(Spare));
        Assert.Equal(Minutes(7), match.PlayTimeOf(_evening.Player(1, 2).Id));
        Assert.Equal(TimeSpan.Zero, match.PlayTimeOf(_evening.Player(2, 6).Id));
    }

    [Fact]
    public void Statistics_PlayerWhoStayedOnBench_DidNotPlayMatch()
    {
        var match = StartMatch();
        match.ScoreGoal(Starter, Minutes(1));
        match.Substitute(_evening.Game, Starter, Spare, Minutes(2));
        match.TryFinishByTime(Minutes(7));

        Assert.Equal(new PlayerStatistics(0, 1, 1, 1, Minutes(2), 0, 1), StatisticsOf(match, Starter));
        Assert.Equal(new PlayerStatistics(0, 1, 1, 0, Minutes(5), 0, 1), StatisticsOf(match, Spare));
        Assert.Equal(new PlayerStatistics(0, 0, 0, 0, TimeSpan.Zero, 0, 0), StatisticsOf(match, _evening.Player(2, 6).Id));
    }

    [Fact]
    public void Start_TooManyStarters_ExtraPlayersGoToBench()
    {
        var match = Start(bench: []);

        Assert.Equal(5, match.Players.Count(player => player.Side == MatchSide.First && !player.StartsOnBench));
        Assert.Equal(5, match.Players.Count(player => player.Side == MatchSide.Second && !player.StartsOnBench));
    }

    [Fact]
    public void Start_WholeTeamOnBench_Throws()
    {
        Assert.Throws<ArgumentException>(() => Start([.. _evening.Lineup(1).Select(member => member.Id)]));
    }

    [Fact]
    public void ScoreGoal_PlayerOnBench_Throws()
    {
        var match = StartMatch();

        Assert.Throws<ArgumentException>(() => match.ScoreGoal(Spare, Minutes(1)));
        match.Substitute(_evening.Game, Starter, Spare, Minutes(2));
        Assert.Throws<ArgumentException>(() => match.ScoreGoal(Starter, Minutes(3)));
        match.ScoreGoal(Spare, Minutes(4));

        Assert.Equal(new MatchScore(1, 0), match.Score);
    }

    [Fact]
    public void Substitute_ImpossibleChange_Throws()
    {
        var match = StartMatch();
        match.ScoreGoal(Starter, Minutes(1));

        Assert.Throws<ArgumentException>(() => match.Substitute(_evening.Game, Starter, _evening.Player(2, 6).Id, Minutes(2)));
        Assert.Throws<ArgumentException>(() => match.Substitute(_evening.Game, Starter, _evening.Player(1, 2).Id, Minutes(2)));
        Assert.Throws<ArgumentException>(() => match.Substitute(_evening.Game, Spare, Starter, Minutes(2)));
        Assert.Throws<ArgumentException>(() => match.Substitute(_evening.Game, Starter, Spare, Minutes(1)));
        Assert.Throws<InvalidOperationException>(() => match.Substitute(_evening.Game, Starter, Spare, Minutes(7)));
        Assert.Empty(match.Substitutions);
    }

    [Fact]
    public void Substitute_PlayerOfSittingTeam_PlaysOnlyThisMatch()
    {
        var guest = _evening.Player(3).Id;
        var match = StartMatch();

        match.Substitute(_evening.Game, Starter, guest, Minutes(2));
        match.ScoreGoal(guest, Minutes(3));
        match.Substitute(_evening.Game, guest, Spare, Minutes(4));
        match.TryFinishByTime(Minutes(7));

        Assert.Equal(new MatchScore(1, 0), match.Score);
        Assert.Equal(Minutes(2), match.PlayTimeOf(Starter));
        Assert.Equal(new PlayerStatistics(0, 1, 1, 1, Minutes(2), 0, 1), StatisticsOf(match, guest));
        Assert.Equal(_evening.Team(3).Id, _evening.Game.Players.Single(player => player.MemberId == guest).TeamId);
    }

    [Fact]
    public void Substitute_GuestForOtherSide_Throws()
    {
        var guest = _evening.Player(3).Id;
        var match = StartMatch();
        match.Substitute(_evening.Game, Starter, guest, Minutes(2));
        match.Substitute(_evening.Game, guest, Starter, Minutes(3));

        Assert.Throws<ArgumentException>(
            () => match.Substitute(_evening.Game, _evening.Player(2).Id, guest, Minutes(4)));
        Assert.Throws<ArgumentException>(
            () => match.Substitute(_evening.Game, Starter, Guid.NewGuid(), Minutes(4)));
    }

    [Fact]
    public void UndoLastSubstitution_Guest_LeavesMatchOnlyAfterFirstEntry()
    {
        var guest = _evening.Player(3).Id;
        var match = StartMatch();
        match.Substitute(_evening.Game, Starter, guest, Minutes(2));
        match.Substitute(_evening.Game, guest, Starter, Minutes(3));
        match.Substitute(_evening.Game, Starter, guest, Minutes(4));

        match.UndoLastSubstitution();
        Assert.Contains(match.Players, player => player.MemberId == guest);
        match.UndoLastSubstitution();
        match.UndoLastSubstitution();

        Assert.DoesNotContain(match.Players, player => player.MemberId == guest);
        match.Substitute(_evening.Game, _evening.Player(2).Id, guest, Minutes(5));
        Assert.Equal(MatchSide.Second, match.Players.Single(player => player.MemberId == guest).Side);
    }

    [Fact]
    public void UndoLastSubstitution_OnlyWhenNoGoalFollowed()
    {
        var match = StartMatch();
        Assert.Throws<InvalidOperationException>(match.UndoLastSubstitution);
        match.Substitute(_evening.Game, Starter, Spare, Minutes(2));
        match.ScoreGoal(Spare, Minutes(3));

        Assert.Throws<InvalidOperationException>(match.UndoLastSubstitution);
        match.UndoLastGoal();
        match.UndoLastSubstitution();
        match.ScoreGoal(Starter, Minutes(4));

        Assert.Empty(match.Substitutions);
    }

    [Fact]
    public void Correct_WithSubstitutions_ReplacesThem()
    {
        var match = StartMatch();
        match.Substitute(_evening.Game, Starter, Spare, Minutes(2));
        match.TryFinishByTime(Minutes(7));

        match.Correct(Report([new ReportedSubstitution(Starter, Spare, Minutes(4))]));

        Assert.Equal(Minutes(4), match.PlayTimeOf(Starter));
        Assert.Equal(Minutes(2), match.PlayTimeOf(Spare));
    }

    [Fact]
    public void ScoreGoal_EarlierThanSubstitution_Throws()
    {
        var match = StartMatch();
        match.Substitute(_evening.Game, Starter, Spare, Minutes(2));

        Assert.Throws<ArgumentException>(() => match.ScoreGoal(Spare, Minutes(1)));
    }

    [Fact]
    public void Correct_OldMatchWithoutBench_KeepsWholeLineup()
    {
        var match = Match.Start(_evening.Game, 2, _evening.Team(1), _evening.Team(2), Evening.StartsAt);
        match.TryFinishByTime(Minutes(7));

        match.Correct(new MatchReport(_evening.Lineup(1), _evening.Lineup(2), [], Minutes(6)));

        Assert.Equal(Minutes(6), match.PlayTimeOf(Spare));
    }

    [Fact]
    public void RecordPlayed_ImpossibleReport_Throws()
    {
        var valid = Report([]);
        MatchReport[] reports =
        [
            valid with { Bench = [] },
            valid with { Bench = [.. valid.Bench, _evening.Player(3).Id] },
            valid with { Goals = [new ReportedGoal(Spare)] },
            Report([new ReportedSubstitution(Starter, Spare, Minutes(6.5))]),
            Report([new ReportedSubstitution(Spare, Starter, Minutes(1))]),
            Report([new ReportedSubstitution(Starter, Starter, Minutes(1))]),
            Report([
                new ReportedSubstitution(Starter, Spare, Minutes(1)),
                new ReportedSubstitution(Starter, Spare, Minutes(2))
            ])
        ];

        Record(valid);
        Assert.All(reports, report => Assert.Throws<ArgumentException>(() => Record(report)));
    }

    private static TimeSpan Minutes(double minutes) => TimeSpan.FromMinutes(minutes);

    private static PlayerStatistics StatisticsOf(Match match, Guid memberId) =>
        StatisticsCalculator.Calculate(memberId, [], [match]);

    private Match StartMatch() => Start([Spare, _evening.Player(2, 6).Id]);

    private Match Start(Guid[] bench) => Match.Start(
        _evening.Game,
        2,
        _evening.Team(1),
        _evening.Team(2),
        Evening.StartsAt,
        bench: bench);

    private Match Record(MatchReport report) =>
        Match.RecordPlayed(_evening.Game, 2, _evening.Team(1), _evening.Team(2), report);

    private MatchReport Report(ReportedSubstitution[] substitutions) =>
        new(_evening.Lineup(1), _evening.Lineup(2), [], Minutes(6))
        {
            Bench = [Spare, _evening.Player(2, 6).Id],
            Substitutions = substitutions
        };
}
