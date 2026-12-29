using Zbir.Domain.Games;

namespace Zbir.Domain.Voting;

public sealed class PlayerVote
{
    private PlayerVote(Guid gameId, Guid groupId, Guid voterId, Guid candidateId, DateTimeOffset votedAt)
    {
        GameId = gameId;
        GroupId = groupId;
        VoterId = voterId;
        CandidateId = candidateId;
        VotedAt = votedAt;
    }

    public Guid GameId { get; private set; }

    public Guid GroupId { get; private set; }

    public Guid VoterId { get; private set; }

    public Guid CandidateId { get; private set; }

    public DateTimeOffset VotedAt { get; private set; }

    public static PlayerVote Create(Game game, Guid voterId, Guid candidateId, DateTimeOffset votedAt)
    {
        EnsureAllowed(game, voterId, candidateId, votedAt);

        return new PlayerVote(game.Id, game.GroupId, voterId, candidateId, votedAt.ToUniversalTime());
    }

    public void Change(Game game, Guid candidateId, DateTimeOffset votedAt)
    {
        if (game.Id != GameId)
        {
            throw new ArgumentException("The vote belongs to another game.", nameof(game));
        }

        EnsureAllowed(game, VoterId, candidateId, votedAt);
        CandidateId = candidateId;
        VotedAt = votedAt.ToUniversalTime();
    }

    private static void EnsureAllowed(Game game, Guid voterId, Guid candidateId, DateTimeOffset votedAt)
    {
        if (PlayerVoting.FindRefusal(game, voterId, candidateId, votedAt) is { } refusal)
        {
            throw new InvalidOperationException($"The vote is not allowed: {refusal}.");
        }
    }
}
