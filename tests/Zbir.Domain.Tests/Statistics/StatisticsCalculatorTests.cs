using Zbir.Domain.Games;
using Zbir.Domain.Statistics;
using Zbir.Domain.Tests.Games;

namespace Zbir.Domain.Tests.Statistics;

public class StatisticsCalculatorTests
{
    private readonly Evening _evening = new();
    private readonly List<Match> _matches = [];

    [Fact]
    public void Calculate_SeveralMatches_SumsRecords()
    {
        var scorer = _evening.Player(1);
        _evening.Game.ConfirmAttendance(scorer, Evening.StartsAt);
        Record(2, TimeSpan.FromMinutes(4), scorer.Id, scorer.Id);
        Record(3, TimeSpan.FromMinutes(7));

        Assert.Equal(new PlayerStatistics(1, 2, 1, 2, TimeSpan.FromMinutes(11), 0, 2), StatisticsOf(scorer.Id));
    }

    [Fact]
    public void Calculate_UnknownDuration_IsNotInvented()
    {
        Record(2, duration: null);

        Assert.Equal(new PlayerStatistics(0, 1, 0, 0, TimeSpan.Zero, 1, 1), StatisticsOf(_evening.Player(1).Id));
    }

    [Fact]
    public void Calculate_MatchInProgress_IsIgnored()
    {
        var scorer = _evening.Player(1);
        var match = Match.Start(_evening.Game, 1, _evening.Team(1), _evening.Team(2), Evening.StartsAt);
        match.ScoreGoal(scorer.Id, TimeSpan.FromMinutes(1));
        _matches.Add(match);

        Assert.Equal(new PlayerStatistics(0, 0, 0, 0, TimeSpan.Zero, 0, 0), StatisticsOf(scorer.Id));
    }

    [Fact]
    public void Calculate_CorrectedMatch_UpdatesEveryAffectedPlayer()
    {
        var wrongScorer = _evening.Player(1);
        var rightScorer = _evening.Player(2);
        var absentPlayer = _evening.Player(1, 5);
        var match = Record(2, TimeSpan.FromMinutes(7), wrongScorer.Id);

        match.Correct(new MatchReport(
            [.. _evening.Lineup(1).Take(4)],
            _evening.Lineup(2),
            [new ReportedGoal(rightScorer.Id)],
            TimeSpan.FromMinutes(6)));

        var time = TimeSpan.FromMinutes(6);
        Assert.Equal(new PlayerStatistics(0, 1, 0, 0, time, 0, 1), StatisticsOf(wrongScorer.Id));
        Assert.Equal(new PlayerStatistics(0, 1, 1, 1, time, 0, 1), StatisticsOf(rightScorer.Id));
        Assert.Equal(new PlayerStatistics(0, 0, 0, 0, TimeSpan.Zero, 0, 0), StatisticsOf(absentPlayer.Id));
    }

    [Fact]
    public void Calculate_RevokedAttendance_IsNotCounted()
    {
        var member = _evening.Player(1);
        _evening.Game.ConfirmAttendance(member, Evening.StartsAt);
        Assert.Equal(1, StatisticsOf(member.Id).GamesAttended);

        _evening.Game.RevokeAttendance(member.Id);

        Assert.Equal(0, StatisticsOf(member.Id).GamesAttended);
    }

    [Fact]
    public void Calculate_MissedMatch_StartsNewStreak()
    {
        var player = _evening.Player(1).Id;
        Record(4, duration: null);
        Record(1, duration: null, player);
        RecordWithout(3, player);
        Record(5, duration: null);
        Record(2, duration: null);
        Record(6, duration: null);

        Assert.Equal(3, StatisticsOf(player).LongestStreak);
        Assert.Equal(6, StatisticsOf(_evening.Player(2).Id).LongestStreak);
    }

    [Fact]
    public void Calculate_NextEvening_StartsNewStreak()
    {
        var player = _evening.Player(1);
        var nextGame = Game.Create(_evening.Game.GroupId, Evening.StartsAt.AddDays(7), Evening.StartsAt);
        nextGame.SetTeams([[player], [_evening.Player(2)]]);
        Record(1, duration: null, player.Id);
        Record(2, duration: null);
        _matches.Add(Match.RecordPlayed(
            nextGame,
            3,
            nextGame.Teams.First(),
            nextGame.Teams.Last(),
            new MatchReport([player], [_evening.Player(2)], [])));

        Assert.Equal(2, StatisticsOf(player.Id).LongestStreak);
        Assert.Equal(3, StatisticsOf(player.Id).Matches);
    }

    [Fact]
    public void CalculatePairs_Teammates_CountsMatchesAndWins()
    {
        var player = _evening.Player(1).Id;
        var teammate = _evening.Player(1, 2).Id;
        Record(1, duration: null, player);
        Record(2, duration: null);
        Record(3, duration: null, _evening.Player(2).Id);
        RecordWithout(4, player);

        Assert.Equal((3, 1), PairOf(player, teammate));
        Assert.Equal((4, 1), PairOf(teammate, _evening.Player(1, 3).Id));
        Assert.Equal((4, 1), PairOf(_evening.Player(2).Id, _evening.Player(2, 2).Id));
        Assert.Null(PairOf(player, _evening.Player(2).Id));
    }

    [Fact]
    public void CalculatePairs_PlayerOnBenchOrMatchInProgress_IsIgnored()
    {
        var spare = _evening.Player(1, 5).Id;
        var match = Match.Start(
            _evening.Game,
            1,
            _evening.Team(1),
            _evening.Team(2),
            Evening.StartsAt,
            bench: [spare]);
        _matches.Add(match);

        Assert.Empty(StatisticsCalculator.CalculatePairs(_matches));

        match.ScoreGoal(_evening.Player(1).Id, TimeSpan.FromMinutes(1));
        match.ScoreGoal(_evening.Player(1).Id, TimeSpan.FromMinutes(2));

        Assert.Equal((1, 1), PairOf(_evening.Player(1).Id, _evening.Player(1, 2).Id));
        Assert.Null(PairOf(_evening.Player(1).Id, spare));
    }

    private (int Matches, int Wins)? PairOf(Guid firstId, Guid secondId) =>
        StatisticsCalculator.CalculatePairs(_matches).SingleOrDefault(pair =>
            (pair.FirstMemberId == firstId && pair.SecondMemberId == secondId)
            || (pair.FirstMemberId == secondId && pair.SecondMemberId == firstId)) is { } found
            ? (found.Matches, found.Wins)
            : null;

    private void RecordWithout(int number, Guid memberId) => _matches.Add(Match.RecordPlayed(
        _evening.Game,
        number,
        _evening.Team(1),
        _evening.Team(2),
        new MatchReport(
            [.. _evening.Lineup(1).Where(member => member.Id != memberId)],
            _evening.Lineup(2),
            [])));

    private Match Record(int number, TimeSpan? duration, params Guid[] scorerIds)
    {
        var report = new MatchReport(
            _evening.Lineup(1),
            _evening.Lineup(2),
            [.. scorerIds.Select(id => new ReportedGoal(id))],
            duration);
        var match = Match.RecordPlayed(_evening.Game, number, _evening.Team(1), _evening.Team(2), report);
        _matches.Add(match);

        return match;
    }

    private PlayerStatistics StatisticsOf(Guid memberId) =>
        StatisticsCalculator.Calculate(memberId, [_evening.Game], _matches);
}
