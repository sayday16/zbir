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

        Assert.Equal(new PlayerStatistics(1, 2, 1, 2, TimeSpan.FromMinutes(11), 0), StatisticsOf(scorer.Id));
    }

    [Fact]
    public void Calculate_UnknownDuration_IsNotInvented()
    {
        Record(2, duration: null);

        Assert.Equal(new PlayerStatistics(0, 1, 0, 0, TimeSpan.Zero, 1), StatisticsOf(_evening.Player(1).Id));
    }

    [Fact]
    public void Calculate_MatchInProgress_IsIgnored()
    {
        var scorer = _evening.Player(1);
        var match = Match.Start(_evening.Game, 1, _evening.Team(1), _evening.Team(2), Evening.StartsAt);
        match.ScoreGoal(scorer.Id, TimeSpan.FromMinutes(1));
        _matches.Add(match);

        Assert.Equal(new PlayerStatistics(0, 0, 0, 0, TimeSpan.Zero, 0), StatisticsOf(scorer.Id));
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
        Assert.Equal(new PlayerStatistics(0, 1, 0, 0, time, 0), StatisticsOf(wrongScorer.Id));
        Assert.Equal(new PlayerStatistics(0, 1, 1, 1, time, 0), StatisticsOf(rightScorer.Id));
        Assert.Equal(new PlayerStatistics(0, 0, 0, 0, TimeSpan.Zero, 0), StatisticsOf(absentPlayer.Id));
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
