namespace Zbir.Domain.Games;

public sealed class MatchPlayer
{
    internal MatchPlayer(Guid matchId, Guid memberId, Guid groupId, MatchSide side)
    {
        MatchId = matchId;
        MemberId = memberId;
        GroupId = groupId;
        Side = side;
    }

    public Guid MatchId { get; private set; }

    public Guid MemberId { get; private set; }

    public Guid GroupId { get; private set; }

    public MatchSide Side { get; private set; }

    public bool StartsOnBench { get; private set; }

    public bool IsGuest { get; private set; }

    internal static MatchPlayer Guest(Guid matchId, Guid memberId, Guid groupId, MatchSide side) =>
        new(matchId, memberId, groupId, side) { StartsOnBench = true, IsGuest = true };

    internal void SetStartsOnBench(bool startsOnBench) => StartsOnBench = startsOnBench;

    internal void MoveTo(MatchSide side) => Side = side;
}
