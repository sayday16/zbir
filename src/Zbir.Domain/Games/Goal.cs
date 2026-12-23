namespace Zbir.Domain.Games;

public sealed class Goal
{
    internal Goal(Guid id, Guid matchId, Guid memberId, Guid groupId, TimeSpan? elapsed)
    {
        Id = id;
        MatchId = matchId;
        MemberId = memberId;
        GroupId = groupId;
        Elapsed = elapsed;
    }

    public Guid Id { get; private set; }

    public Guid MatchId { get; private set; }

    public Guid MemberId { get; private set; }

    public Guid GroupId { get; private set; }

    public TimeSpan? Elapsed { get; private set; }
}
