namespace Zbir.Domain.Statistics;

public static class Leaderboard
{
    public static IReadOnlyList<Ranked<T>> Rank<T>(IEnumerable<T> items, Func<T, double> score)
    {
        var ranked = new List<Ranked<T>>();
        var previousScore = double.NaN;

        foreach (var item in items.Where(item => score(item) > 0).OrderByDescending(score))
        {
            var currentScore = score(item);
            var place = currentScore == previousScore ? ranked[^1].Place : ranked.Count + 1;
            ranked.Add(new Ranked<T>(place, item));
            previousScore = currentScore;
        }

        return ranked;
    }
}

public sealed record Ranked<T>(int Place, T Item);
