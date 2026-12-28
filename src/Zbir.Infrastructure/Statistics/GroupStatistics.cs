namespace Zbir.Infrastructure.Statistics;

public sealed record GroupStatistics(
    Guid MemberId,
    string? Month,
    IReadOnlyList<string> Months,
    IReadOnlyList<PlayerRow> Players,
    IReadOnlyList<LeaderRow> Scorers,
    IReadOnlyList<LeaderRow> Winners,
    IReadOnlyList<LeaderRow> Streaks,
    int MinPairMatches,
    IReadOnlyList<PairRow> Pairs);

public sealed record PlayerRow(
    Guid MemberId,
    string DisplayName,
    int GamesAttended,
    int Matches,
    int Wins,
    int Goals,
    long KnownPlayTimeMs,
    int MatchesWithUnknownTime,
    int LongestStreak);

public sealed record LeaderRow(int Place, Guid MemberId, int Value);

public sealed record PairRow(int Place, Guid FirstMemberId, Guid SecondMemberId, int Matches, int Wins);
