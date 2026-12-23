using Zbir.Domain.Groups;

namespace Zbir.Domain.Games;

public sealed record MatchReport(
    IReadOnlyCollection<Member> FirstLineup,
    IReadOnlyCollection<Member> SecondLineup,
    IReadOnlyCollection<ReportedGoal> Goals,
    TimeSpan? Duration = null);

public sealed record ReportedGoal(Guid MemberId, TimeSpan? Elapsed = null);
