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
            .Where(match => match.IsFinished)
            .Select(match => (Match: match, Player: match.Players.SingleOrDefault(player => player.MemberId == memberId)))
            .Where(played => played.Player is not null)
            .ToList();

        return new PlayerStatistics(
            games.Count(game => game.Attendances.Any(attendance => attendance.MemberId == memberId)),
            playedMatches.Count,
            playedMatches.Count(played => played.Match.Score.Winner == played.Player!.Side),
            playedMatches.Sum(played => played.Match.Goals.Count(goal => goal.MemberId == memberId)),
            playedMatches.Aggregate(
                TimeSpan.Zero,
                (total, played) => total + (played.Match.Duration ?? TimeSpan.Zero)),
            playedMatches.Count(played => played.Match.Duration is null));
    }
}
