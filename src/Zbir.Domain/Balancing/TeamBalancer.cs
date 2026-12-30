using Zbir.Domain.Games;

namespace Zbir.Domain.Balancing;

public static class TeamBalancer
{
    public const double AllowedExtraGap = 0.1;

    private const int AttemptCount = 40;
    private const double SmallestImprovement = 1e-9;

    public static IReadOnlyList<IReadOnlyList<Guid>> Propose(
        IReadOnlyDictionary<Guid, double> strengths,
        int teamCount,
        IReadOnlyCollection<IReadOnlyCollection<Guid>> currentLineups,
        Random random)
    {
        Game.EnsureSupportedTeamCount(teamCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(strengths.Count, teamCount);

        Guid[][][] proposals =
        [
            .. Enumerable.Range(0, AttemptCount).Select(_ => CreateBalanced(strengths, teamCount, random))
        ];
        var allowedGap = proposals.Min(teams => GetGap(teams, strengths)) + AllowedExtraGap;
        Guid[][][] even = [.. proposals.Where(teams => GetGap(teams, strengths) <= allowedGap)];

        return even.FirstOrDefault(teams => !IsSameSplit(teams, currentLineups)) ?? even[0];
    }

    public static double GetGap(
        IReadOnlyCollection<IReadOnlyCollection<Guid>> teams,
        IReadOnlyDictionary<Guid, double> strengths)
    {
        double[] averages = [.. teams.Select(team => team.Average(memberId => strengths[memberId]))];

        return averages.Max() - averages.Min();
    }

    private static Guid[][] CreateBalanced(
        IReadOnlyDictionary<Guid, double> strengths,
        int teamCount,
        Random random)
    {
        var target = strengths.Values.Average();
        Guid[] players = [.. strengths.Keys.Order()];
        random.Shuffle(players);
        Guid[][] teams =
        [
            .. players
                .Index()
                .GroupBy(player => player.Index % teamCount, player => player.Item)
                .Select(team => team.ToArray())
        ];

        while (TryImprove(teams, strengths, target))
        {
        }

        return teams;
    }

    private static bool TryImprove(
        Guid[][] teams,
        IReadOnlyDictionary<Guid, double> strengths,
        double target)
    {
        var averages = teams.Select(team => team.Average(memberId => strengths[memberId])).ToArray();
        var bestImprovement = SmallestImprovement;
        (int FirstTeam, int First, int SecondTeam, int Second)? best = null;

        for (var firstTeam = 0; firstTeam < teams.Length; firstTeam++)
        {
            for (var secondTeam = firstTeam + 1; secondTeam < teams.Length; secondTeam++)
            {
                for (var first = 0; first < teams[firstTeam].Length; first++)
                {
                    for (var second = 0; second < teams[secondTeam].Length; second++)
                    {
                        var transfer = strengths[teams[secondTeam][second]] - strengths[teams[firstTeam][first]];
                        var improvement =
                            Square(averages[firstTeam] - target)
                            + Square(averages[secondTeam] - target)
                            - Square(averages[firstTeam] + transfer / teams[firstTeam].Length - target)
                            - Square(averages[secondTeam] - transfer / teams[secondTeam].Length - target);

                        if (improvement > bestImprovement)
                        {
                            bestImprovement = improvement;
                            best = (firstTeam, first, secondTeam, second);
                        }
                    }
                }
            }
        }

        if (best is not { } swap)
        {
            return false;
        }

        (teams[swap.FirstTeam][swap.First], teams[swap.SecondTeam][swap.Second]) =
            (teams[swap.SecondTeam][swap.Second], teams[swap.FirstTeam][swap.First]);

        return true;
    }

    private static bool IsSameSplit(Guid[][] teams, IReadOnlyCollection<IReadOnlyCollection<Guid>> lineups) =>
        teams.Length == lineups.Count
        && teams.All(team => lineups.Any(lineup => lineup.ToHashSet().SetEquals(team)));

    private static double Square(double value) => value * value;
}
