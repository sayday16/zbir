namespace Zbir.Infrastructure.Games;

public sealed record GameCaller(Guid GameId, Guid GroupId, Guid MemberId, bool IsOrganizer)
{
    public void EnsureOrganizer()
    {
        if (!IsOrganizer)
        {
            throw new GameException(GameErrorKind.Forbidden, GameErrors.OrganizerOnly);
        }
    }
}
