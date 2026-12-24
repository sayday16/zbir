using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Domain.Recording;

public sealed class RecordingSession
{
    private RecordingSession(Guid id, Guid groupId, Guid gameId, Guid memberId, DateTimeOffset startedAt)
    {
        Id = id;
        GroupId = groupId;
        GameId = gameId;
        MemberId = memberId;
        StartedAt = startedAt;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public Guid GameId { get; private set; }

    public Guid MemberId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public bool IsActive => EndedAt is null;

    public static RecordingSession Start(Game game, Member member, DateTimeOffset startedAt)
    {
        if (member.GroupId != game.GroupId)
        {
            throw new ArgumentException("Member belongs to another group.", nameof(member));
        }

        return new RecordingSession(
            Guid.CreateVersion7(),
            game.GroupId,
            game.Id,
            member.Id,
            startedAt.ToUniversalTime());
    }

    public void End(DateTimeOffset endedAt)
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("Recording is already ended.");
        }

        EndedAt = endedAt.ToUniversalTime();
    }
}
