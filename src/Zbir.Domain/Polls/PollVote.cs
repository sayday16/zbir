namespace Zbir.Domain.Polls;

public sealed class PollVote
{
    private PollVote(Guid gamePollId, Guid groupId, long telegramUserId, bool willCome, DateTimeOffset votedAt)
    {
        GamePollId = gamePollId;
        GroupId = groupId;
        TelegramUserId = telegramUserId;
        WillCome = willCome;
        VotedAt = votedAt;
    }

    public Guid GamePollId { get; private set; }

    public Guid GroupId { get; private set; }

    public long TelegramUserId { get; private set; }

    public bool WillCome { get; private set; }

    public DateTimeOffset VotedAt { get; private set; }

    public static PollVote Create(GamePoll poll, long telegramUserId, bool willCome, DateTimeOffset votedAt) =>
        new(poll.Id, poll.GroupId, telegramUserId, willCome, votedAt.ToUniversalTime());

    public void Change(bool willCome, DateTimeOffset votedAt)
    {
        WillCome = willCome;
        VotedAt = votedAt.ToUniversalTime();
    }
}
