namespace Zbir.Domain.Games;

public sealed class Team
{
    internal Team(Guid id, Guid groupId, Guid gameId, int number)
    {
        Id = id;
        GroupId = groupId;
        GameId = gameId;
        Number = number;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public Guid GameId { get; private set; }

    public int Number { get; private set; }
}
