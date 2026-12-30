using Zbir.Domain.Voting;

namespace Zbir.Infrastructure.Voting;

public sealed record VotingState(
    VotingPhase Phase,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int VoterCount,
    Guid? MyCandidateId,
    IReadOnlyList<Guid> WinnerIds,
    int WinnerVotes);
