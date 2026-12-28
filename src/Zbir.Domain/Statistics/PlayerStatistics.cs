namespace Zbir.Domain.Statistics;

public sealed record PlayerStatistics(
    int GamesAttended,
    int Matches,
    int Wins,
    int Goals,
    TimeSpan KnownPlayTime,
    int MatchesWithUnknownTime,
    int LongestStreak);
