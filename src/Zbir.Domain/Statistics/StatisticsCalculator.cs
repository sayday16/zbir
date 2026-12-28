using Zbir.Domain.Games;

namespace Zbir.Domain.Statistics;

public static class StatisticsCalculator
{
    public static PlayerStatistics Calculate(
        Guid memberId,
        IReadOnlyCollection<Game> games,
        IReadOnlyCollection<Match> matches)
    {
        var playedMatches = matches
            .Where(match => match.IsFinished && match.HasPlayed(memberId))
            .Select(match => (Match: match, Player: match.Players.Single(player => player.MemberId == memberId)))
            .ToList();

        return new PlayerStatistics(
            games.Count(game => game.Attendances.Any(attendance => attendance.MemberId == memberId)),
            playedMatches.Count,
            playedMatches.Count(played => played.Match.Score.Winner == played.Player.Side),
            playedMatches.Sum(played => played.Match.Goals.Count(goal => goal.MemberId == memberId)),
            playedMatches.Aggregate(
                TimeSpan.Zero,
                (total, played) => total + (played.Match.PlayTimeOf(memberId) ?? TimeSpan.Zero)),
            playedMatches.Count(played => played.Match.Duration is null),
            FindLongestStreak(memberId, matches));
    }

    public static IReadOnlyList<PlayerPair> CalculatePairs(IReadOnlyCollection<Match> matches) =>
    [
        .. matches
            .Where(match => match.IsFinished)
            .SelectMany(GetTeammates)
            .GroupBy(teammates => (teammates.First, teammates.Second))
            .Select(pair => new PlayerPair(
                pair.Key.First,
                pair.Key.Second,
                pair.Count(),
                pair.Count(teammates => teammates.HasWon)))
    ];

    private static IEnumerable<(Guid First, Guid Second, bool HasWon)> GetTeammates(Match match)
    {
        var winner = match.Score.Winner;

        foreach (var side in match.Players
            .Where(player => match.HasPlayed(player.MemberId))
            .GroupBy(player => player.Side, player => player.MemberId))
        {
            Guid[] memberIds = [.. side.Order()];

            for (var first = 0; first < memberIds.Length; first++)
            {
                for (var second = first + 1; second < memberIds.Length; second++)
                {
                    yield return (memberIds[first], memberIds[second], side.Key == winner);
                }
            }
        }
    }

    private static int FindLongestStreak(Guid memberId, IReadOnlyCollection<Match> matches)
    {
        var longest = 0;

        foreach (var evening in matches.Where(match => match.IsFinished).GroupBy(match => match.GameId))
        {
            var current = 0;

            foreach (var match in evening.OrderBy(match => match.Number))
            {
                current = match.HasPlayed(memberId) ? current + 1 : 0;
                longest = Math.Max(longest, current);
            }
        }

        return longest;
    }
}
