namespace Zbir.Domain.Balancing;

public static class PlayerStrength
{
    public const int AverageMatches = 10;

    private const double SmallestDeviation = 1e-9;

    public static IReadOnlyDictionary<Guid, double> Calculate(IReadOnlyCollection<PlayerRecord> records)
    {
        var wins = CompareWithAverage(records, record => record.Wins);
        var goals = CompareWithAverage(records, record => record.Goals);

        return records.ToDictionary(
            record => record.MemberId,
            record => (wins[record.MemberId] + goals[record.MemberId]) / 2);
    }

    private static Dictionary<Guid, double> CompareWithAverage(
        IReadOnlyCollection<PlayerRecord> records,
        Func<PlayerRecord, int> count)
    {
        var totalMatches = records.Sum(record => record.Matches);
        var average = totalMatches == 0 ? 0 : (double)records.Sum(count) / totalMatches;
        var differences = records.ToDictionary(
            record => record.MemberId,
            record => (count(record) - average * record.Matches) / (record.Matches + AverageMatches));
        double[] played =
        [
            .. records.Where(record => record.Matches > 0).Select(record => differences[record.MemberId])
        ];
        var deviation = played.Length == 0 ? 0 : Math.Sqrt(played.Average(difference => difference * difference));

        return differences.ToDictionary(
            difference => difference.Key,
            difference => deviation < SmallestDeviation ? 0 : difference.Value / deviation);
    }
}
