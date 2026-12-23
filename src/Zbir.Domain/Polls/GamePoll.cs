using Zbir.Domain.Games;

namespace Zbir.Domain.Polls;

public sealed class GamePoll
{
    public static readonly TimeSpan SendingTimeout = TimeSpan.FromMinutes(5);

    private GamePoll(Guid id, Guid groupId, Guid gameId, DateTimeOffset startedAt)
    {
        Id = id;
        GroupId = groupId;
        GameId = gameId;
        StartedAt = startedAt;
        Status = GamePollStatus.Sending;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public Guid GameId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public GamePollStatus Status { get; private set; }

    public string? TelegramPollId { get; private set; }

    public static GamePoll Start(Game game, DateTimeOffset startedAt) =>
        new(Guid.CreateVersion7(), game.GroupId, game.Id, startedAt.ToUniversalTime());

    public void ConfirmSent(string telegramPollId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(telegramPollId);
        TelegramPollId = telegramPollId;
        Status = GamePollStatus.Sent;
    }

    public void MarkUnconfirmed()
    {
        if (Status != GamePollStatus.Sending)
        {
            throw new InvalidOperationException("Only a poll that is being sent can be unconfirmed.");
        }

        Status = GamePollStatus.Unconfirmed;
    }
}
