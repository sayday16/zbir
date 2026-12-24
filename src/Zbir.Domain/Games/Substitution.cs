namespace Zbir.Domain.Games;

public sealed class Substitution
{
    internal Substitution(
        Guid id,
        Guid matchId,
        Guid groupId,
        Guid outMemberId,
        Guid inMemberId,
        TimeSpan elapsed)
    {
        Id = id;
        MatchId = matchId;
        GroupId = groupId;
        OutMemberId = outMemberId;
        InMemberId = inMemberId;
        Elapsed = elapsed;
    }

    public Guid Id { get; private set; }

    public Guid MatchId { get; private set; }

    public Guid GroupId { get; private set; }

    public Guid OutMemberId { get; private set; }

    public Guid InMemberId { get; private set; }

    public TimeSpan Elapsed { get; private set; }

    internal bool Involves(Guid memberId) => OutMemberId == memberId || InMemberId == memberId;
}
