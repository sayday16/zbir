using Zbir.Domain.Games;
using Zbir.Domain.Polls;

namespace Zbir.Domain.Tests.Polls;

public class GamePollTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 18, 13, 0, 0, TimeSpan.Zero);

    private readonly GamePoll _poll = GamePoll.Start(Game.Create(Guid.NewGuid(), Now.AddDays(1), Now), Now);

    [Fact]
    public void ConfirmSent_NewPoll_KeepsTelegramId()
    {
        _poll.ConfirmSent("poll-1");

        Assert.Equal(GamePollStatus.Sent, _poll.Status);
        Assert.Equal("poll-1", _poll.TelegramPollId);
    }

    [Fact]
    public void MarkUnconfirmed_SentPoll_Throws()
    {
        _poll.ConfirmSent("poll-1");

        Assert.Throws<InvalidOperationException>(_poll.MarkUnconfirmed);
    }
}
