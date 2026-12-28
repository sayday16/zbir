using Zbir.Domain.Statistics;

namespace Zbir.Domain.Tests.Statistics;

public class LeaderboardTests
{
    [Fact]
    public void Rank_EqualScores_SharePlace()
    {
        int[] scores = [3, 7, 5, 3, 5, 1];

        Assert.Equal(
            [(1, 7), (2, 5), (2, 5), (4, 3), (4, 3), (6, 1)],
            Leaderboard.Rank(scores, score => score).Select(ranked => (ranked.Place, ranked.Item)));
    }

    [Fact]
    public void Rank_EqualScores_KeepsGivenOrder()
    {
        string[] names = ["Б", "А", "В"];

        Assert.Equal(["Б", "А", "В"], Leaderboard.Rank(names, _ => 1).Select(ranked => ranked.Item));
    }

    [Fact]
    public void Rank_ZeroScore_IsNotLeader()
    {
        Assert.Empty(Leaderboard.Rank([0, 0], score => score));
    }

    [Fact]
    public void Rank_SameShareOfDifferentTotals_SharesPlace()
    {
        PlayerPair[] pairs =
        [
            new(Guid.NewGuid(), Guid.NewGuid(), 15, 5),
            new(Guid.NewGuid(), Guid.NewGuid(), 12, 4),
            new(Guid.NewGuid(), Guid.NewGuid(), 10, 6)
        ];

        Assert.Equal(
            [(1, 10), (2, 15), (2, 12)],
            Leaderboard.Rank(pairs, pair => (double)pair.Wins / pair.Matches).Select(ranked => (ranked.Place, ranked.Item.Matches)));
    }
}
