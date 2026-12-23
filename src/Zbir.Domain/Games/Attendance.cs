namespace Zbir.Domain.Games;

public sealed class Attendance
{
    internal Attendance(Guid gameId, Guid memberId, Guid groupId, DateTimeOffset confirmedAt)
    {
        GameId = gameId;
        MemberId = memberId;
        GroupId = groupId;
        ConfirmedAt = confirmedAt;
    }

    public Guid GameId { get; private set; }

    public Guid MemberId { get; private set; }

    public Guid GroupId { get; private set; }

    public DateTimeOffset ConfirmedAt { get; private set; }
}
