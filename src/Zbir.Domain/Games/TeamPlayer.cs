namespace Zbir.Domain.Games;

public sealed class TeamPlayer
{
    internal TeamPlayer(Guid gameId, Guid memberId, Guid groupId, Guid teamId)
    {
        GameId = gameId;
        MemberId = memberId;
        GroupId = groupId;
        TeamId = teamId;
    }

    public Guid GameId { get; private set; }

    public Guid MemberId { get; private set; }

    public Guid GroupId { get; private set; }

    public Guid TeamId { get; private set; }

    internal void MoveTo(Team team) => TeamId = team.Id;
}
