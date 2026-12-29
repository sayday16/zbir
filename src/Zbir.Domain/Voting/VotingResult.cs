namespace Zbir.Domain.Voting;

public sealed record VotingResult(int VoterCount, IReadOnlyList<Guid> WinnerIds, int WinnerVotes);
