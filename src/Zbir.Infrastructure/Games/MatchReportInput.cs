namespace Zbir.Infrastructure.Games;

public sealed record MatchReportInput(
    IReadOnlyList<Guid> FirstLineup,
    IReadOnlyList<Guid> SecondLineup,
    IReadOnlyList<GoalInput> Goals,
    long? DurationMs = null);

public sealed record GoalInput(Guid MemberId, long? ElapsedMs = null);

public sealed record PlayedMatchInput(Guid Id, Guid FirstTeamId, Guid SecondTeamId, MatchReportInput Report);
