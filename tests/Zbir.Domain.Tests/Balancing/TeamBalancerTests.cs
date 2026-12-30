using Zbir.Domain.Balancing;

namespace Zbir.Domain.Tests.Balancing;

public class TeamBalancerTests
{
    private readonly Random _random = new(8);

    [Theory]
    [InlineData(2, 2)]
    [InlineData(10, 2)]
    [InlineData(16, 3)]
    [InlineData(17, 4)]
    [InlineData(24, 4)]
    public void Propose_AnyCount_SplitsEveryoneIntoSimilarSizes(int playerCount, int teamCount)
    {
        var strengths = CreateStrengths(Enumerable.Range(0, playerCount).Select(_ => _random.NextDouble() * 4 - 2));

        var teams = TeamBalancer.Propose(strengths, teamCount, [], _random);

        Assert.Equal(teamCount, teams.Count);
        Assert.Equal(strengths.Keys.Order(), teams.SelectMany(team => team).Order());
        Assert.InRange(teams.Max(team => team.Count) - teams.Min(team => team.Count), 0, 1);
    }

    [Fact]
    public void Propose_StrongAndWeakPlayers_AreShared()
    {
        var strengths = CreateStrengths([2, 2, 2, 0, 0, 0, 0, 0, 0, -2, -2, -2]);

        var teams = TeamBalancer.Propose(strengths, 3, [], _random);

        Assert.All(teams, team => Assert.Equal(0, team.Sum(memberId => strengths[memberId]), precision: 9));
    }

    [Theory]
    [InlineData(15, 3)]
    [InlineData(17, 3)]
    [InlineData(20, 4)]
    public void Propose_DifferentPlayers_KeepsSmallGap(int playerCount, int teamCount)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var strengths = CreateStrengths(Enumerable.Range(0, playerCount).Select(_ => _random.NextDouble() * 4 - 2));

            var teams = TeamBalancer.Propose(strengths, teamCount, [], _random);

            Assert.InRange(TeamBalancer.GetGap(teams, strengths), 0, 0.25);
        }
    }

    [Fact]
    public void Propose_Again_GivesAnotherSplit()
    {
        var strengths = CreateStrengths(Enumerable.Range(0, 15).Select(_ => _random.NextDouble() * 4 - 2));
        IReadOnlyList<IReadOnlyList<Guid>> current = [];

        for (var attempt = 0; attempt < 10; attempt++)
        {
            var next = TeamBalancer.Propose(strengths, 3, current, _random);

            Assert.False(HasSameTeams(current, next));
            current = next;
        }
    }

    [Fact]
    public void Propose_OnlyOneEvenSplit_KeepsIt()
    {
        var strengths = CreateStrengths([3, 1, -1, -3]);
        var first = TeamBalancer.Propose(strengths, 2, [], _random);

        var second = TeamBalancer.Propose(strengths, 2, first, _random);

        Assert.True(HasSameTeams(first, second));
        Assert.Equal(0, TeamBalancer.GetGap(second, strengths), precision: 9);
    }

    [Fact]
    public void Propose_ImpossibleSplit_IsRejected()
    {
        var strengths = CreateStrengths([0, 0]);

        Assert.Throws<ArgumentOutOfRangeException>(() => TeamBalancer.Propose(strengths, 3, [], _random));
        Assert.Throws<ArgumentOutOfRangeException>(() => TeamBalancer.Propose(strengths, 1, [], _random));
    }

    private static bool HasSameTeams(
        IReadOnlyList<IReadOnlyList<Guid>> first,
        IReadOnlyList<IReadOnlyList<Guid>> second) =>
        first.Count == second.Count && first.All(team => second.Any(other => other.ToHashSet().SetEquals(team)));

    private static Dictionary<Guid, double> CreateStrengths(IEnumerable<double> strengths) =>
        strengths.ToDictionary(_ => Guid.CreateVersion7());
}
