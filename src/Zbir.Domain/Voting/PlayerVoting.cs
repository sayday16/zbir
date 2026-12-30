using Zbir.Domain.Games;

namespace Zbir.Domain.Voting;

public static class PlayerVoting
{
    public const int MinVoters = 3;

    public static readonly TimeSpan StartDelay = TimeSpan.FromHours(2);
    public static readonly TimeOnly EndTime = new(20, 0);
    public static readonly TimeOnly ResultEndTime = new(21, 0);

    public static DateTimeOffset GetStart(DateTimeOffset gameStartsAt) => gameStartsAt + StartDelay;

    public static DateTimeOffset GetEnd(DateTimeOffset gameStartsAt) => GetNextDay(gameStartsAt, EndTime);

    public static DateTimeOffset GetResultEnd(DateTimeOffset gameStartsAt) => GetNextDay(gameStartsAt, ResultEndTime);

    public static VotingPhase GetPhase(Game game, DateTimeOffset now)
    {
        if (now >= GetEnd(game.StartsAt))
        {
            return VotingPhase.Finished;
        }

        return now >= GetStart(game.StartsAt) && game.Attendances.Count >= MinVoters
            ? VotingPhase.Open
            : VotingPhase.Waiting;
    }

    public static VoteRefusal? FindRefusal(Game game, Guid voterId, Guid candidateId, DateTimeOffset now)
    {
        if (GetPhase(game, now) != VotingPhase.Open)
        {
            return VoteRefusal.Closed;
        }

        if (!HasAttended(game, voterId))
        {
            return VoteRefusal.VoterAbsent;
        }

        if (voterId == candidateId)
        {
            return VoteRefusal.SelfVote;
        }

        return HasAttended(game, candidateId) ? null : VoteRefusal.CandidateAbsent;
    }

    public static VotingResult CountVotes(Game game, IEnumerable<PlayerVote> votes)
    {
        PlayerVote[] validVotes = [.. votes.Where(vote => IsValid(game, vote))];

        if (validVotes.Length < MinVoters)
        {
            return new VotingResult(validVotes.Length, [], 0);
        }

        var candidates = validVotes.CountBy(vote => vote.CandidateId).ToArray();
        var winnerVotes = candidates.Max(candidate => candidate.Value);

        return new VotingResult(
            validVotes.Length,
            [.. candidates.Where(candidate => candidate.Value == winnerVotes).Select(candidate => candidate.Key)],
            winnerVotes);
    }

    public static bool IsValid(Game game, PlayerVote vote) =>
        vote.GameId == game.Id && HasAttended(game, vote.VoterId) && HasAttended(game, vote.CandidateId);

    private static bool HasAttended(Game game, Guid memberId) =>
        game.Attendances.Any(attendance => attendance.MemberId == memberId);

    private static DateTimeOffset GetNextDay(DateTimeOffset gameStartsAt, TimeOnly time) =>
        KyivTime.FromLocal(DateOnly.FromDateTime(KyivTime.ToLocal(gameStartsAt)).AddDays(1).ToDateTime(time));
}
