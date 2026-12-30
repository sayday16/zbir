using Zbir.Domain.Outbox;
using Zbir.Domain.Reminders;

namespace Zbir.Domain.Tests.Outbox;

public class OutboxMessageTests
{
    private const string Reason = "No connection";

    private static readonly DateTimeOffset Now = new(2026, 1, 20, 11, 0, 0, TimeSpan.Zero);

    [Fact]
    public void RetryLater_EachFailure_WaitsLonger()
    {
        var message = CreateMessage();
        var delays = new List<double>();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var now = message.NextAttemptAt;
            message.StartAttempt(now);
            message.RetryLater(now, Reason);
            delays.Add((message.NextAttemptAt - now).TotalMinutes);
        }

        Assert.Equal([1, 5, 15, 30, 30], delays);
        Assert.Equal(5, message.AttemptCount);
    }

    [Theory]
    [InlineData(600, 600)]
    [InlineData(5, 60)]
    public void RetryLater_TelegramAsksToWait_UsesLongerDelay(int requestedSeconds, int expectedSeconds)
    {
        var message = CreateMessage();
        message.StartAttempt(Now);

        message.RetryLater(Now, Reason, TimeSpan.FromSeconds(requestedSeconds));

        Assert.Equal(Now.AddSeconds(expectedSeconds), message.NextAttemptAt);
    }

    [Fact]
    public void RetryLater_AfterExpiration_StopsAtExpiration()
    {
        var message = CreateMessage();
        message.StartAttempt(Now);

        message.RetryLater(Now, Reason, TimeSpan.FromDays(2));

        Assert.Equal(Now.AddHours(24), message.NextAttemptAt);
        Assert.Throws<InvalidOperationException>(() => message.StartAttempt(message.NextAttemptAt));
    }

    [Fact]
    public void CreateForMonth_AnyDay_ExpiresOnEveningOfNextFirstDay()
    {
        var message = OutboxMessage.CreateForMonth(Guid.NewGuid(), -1, "Text", new DateOnly(2025, 12, 15), Now);

        Assert.Equal(new DateOnly(2025, 12, 1), message.StatisticsMonth);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 19, 0, 0, TimeSpan.Zero), message.ExpiresAt);
    }

    [Fact]
    public void StartAttempt_UnknownDelivery_CannotRepeat()
    {
        var message = CreateMessage();
        message.StartAttempt(Now);
        message.MarkUnconfirmed(Now, "Request timed out");

        Assert.Throws<InvalidOperationException>(() => message.StartAttempt(Now.AddHours(1)));
        Assert.Throws<InvalidOperationException>(() => message.RetryLater(Now, Reason));
        Assert.Equal(OutboxStatus.Unconfirmed, message.Status);
    }

    [Fact]
    public void StartAttempt_AlreadySending_IsRejected()
    {
        var message = CreateMessage();
        message.StartAttempt(Now);

        Assert.Throws<InvalidOperationException>(() => message.StartAttempt(Now));
    }

    [Fact]
    public void CreateForReminder_ExpiresAtNineInTheEvening()
    {
        var date = new DateOnly(2026, 1, 20);
        var round = ReminderRound.Create(Guid.NewGuid(), date);
        var reminder = Reminder.Start(round, Guid.NewGuid(), 2000, Now);

        var message = OutboxMessage.CreateForReminder(reminder, 1, "Text", Now);

        Assert.Equal(KyivTime.FromLocal(new DateTime(2026, 1, 20, 21, 0, 0)), message.ExpiresAt);
    }

    [Theory]
    [InlineData(OutboxKind.Reminder)]
    [InlineData(OutboxKind.MonthlyTop)]
    [InlineData(OutboxKind.VotingOpened)]
    [InlineData(OutboxKind.VotingResult)]
    public void Create_KindProtectedFromDuplicates_IsRejected(OutboxKind kind) =>
        Assert.Throws<ArgumentException>(() => OutboxMessage.Create(Guid.NewGuid(), kind, 1, "Text", Now));

    private static OutboxMessage CreateMessage() =>
        OutboxMessage.Create(Guid.NewGuid(), OutboxKind.JoinResult, 1, "Text", Now);
}
