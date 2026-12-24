using Zbir.Domain.Games;

namespace Zbir.Domain.Tests.Games;

public class TeamRotationTests
{
    private readonly List<Match> _matches = [];

    [Fact]
    public void NextPair_NoMatches_StartsWithFirstTwoTeams()
    {
        AssertNextPair(new Evening(), 1, 2);
    }

    [Fact]
    public void NextPair_FourTeams_WinnerStaysAndLongestWaitingEnters()
    {
        var evening = new Evening();

        Play(evening, 1, 2, winner: 1);
        AssertNextPair(evening, 1, 3);
        Play(evening, 1, 3, winner: 3);
        AssertNextPair(evening, 3, 4);
        Play(evening, 3, 4, winner: 3);
        AssertNextPair(evening, 3, 2);
        Play(evening, 3, 2, winner: 2);
        AssertNextPair(evening, 2, 1);
    }

    [Fact]
    public void NextPair_ThreeTeams_WaitingTeamEnters()
    {
        var evening = new Evening(teamCount: 3);

        Play(evening, 1, 2, winner: 2);
        AssertNextPair(evening, 2, 3);
        Play(evening, 2, 3, winner: 2);
        AssertNextPair(evening, 2, 1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(2)]
    public void NextPair_TwoTeams_PlayAgain(int? winner)
    {
        var evening = new Evening(teamCount: 2);

        Play(evening, 1, 2, winner);

        AssertNextPair(evening, 1, 2);
    }

    [Fact]
    public void NextPair_Draw_TeamLongerOnFieldSits()
    {
        var evening = new Evening();

        Play(evening, 1, 2, winner: 1);
        Play(evening, 1, 3, winner: null);

        AssertNextPair(evening, 3, 4);
    }

    [Fact]
    public void NextPair_MatchInProgress_Throws()
    {
        var evening = new Evening();
        _matches.Add(Match.Start(evening.Game, 1, evening.Team(1), evening.Team(2), Evening.StartsAt));

        Assert.Throws<InvalidOperationException>(() => TeamRotation.NextPair(evening.Game.Teams, _matches));
    }

    private void Play(Evening evening, int first, int second, int? winner)
    {
        ReportedGoal[] goals = winner is { } number ? [new ReportedGoal(evening.Player(number).Id)] : [];
        var report = new MatchReport(evening.Lineup(first), evening.Lineup(second), goals);

        _matches.Add(Match.RecordPlayed(
            evening.Game,
            _matches.Count + 1,
            evening.Team(first),
            evening.Team(second),
            report));
    }

    private void AssertNextPair(Evening evening, int first, int second)
    {
        var pair = TeamRotation.NextPair(evening.Game.Teams, _matches);

        Assert.Equal((first, second), (pair?.First.Number, pair?.Second.Number));
    }
}
