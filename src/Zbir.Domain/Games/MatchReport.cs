using Zbir.Domain.Groups;

namespace Zbir.Domain.Games;

public sealed record MatchReport(
    IReadOnlyCollection<Member> FirstLineup,
    IReadOnlyCollection<Member> SecondLineup,
    IReadOnlyCollection<ReportedGoal> Goals,
    TimeSpan? Duration = null)
{
    public IReadOnlyCollection<Guid> Bench { get; init; } = [];

    public IReadOnlyCollection<ReportedSubstitution> Substitutions { get; init; } = [];
}

public sealed record ReportedGoal(Guid MemberId, TimeSpan? Elapsed = null);

public sealed record ReportedSubstitution(Guid OutMemberId, Guid InMemberId, TimeSpan Elapsed);
