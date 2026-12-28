namespace Zbir.Infrastructure.Statistics;

public sealed record MonthLeaders(
    IReadOnlyList<PlayerRow> Players,
    IReadOnlyList<LeaderRow> Scorers,
    IReadOnlyList<LeaderRow> Winners);
