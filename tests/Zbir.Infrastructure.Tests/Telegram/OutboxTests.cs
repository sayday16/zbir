using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Zbir.Domain.Outbox;
using Zbir.Domain.Polls;
using Game = Zbir.Domain.Games.Game;

namespace Zbir.Infrastructure.Tests.Telegram;

public abstract class OutboxTests(PostgresFixture postgres, RabbitMqFixture? rabbitMq)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Name = "Андрій Тестовий";

    private static readonly RequestException NoConnection = new(
        "No connection",
        new HttpRequestException(HttpRequestError.ConnectionError, "No connection"));

    private readonly TelegramScenario _scenario = new(postgres) { RabbitMq = rabbitMq };
    private readonly long _playerId = TelegramScenario.NewTelegramId();

    [Fact]
    public async Task Send_NoConnection_DeliversJoinRequestWithButtonsLater()
    {
        await _scenario.ConnectAsync();
        _scenario.Bot.MessageFailures[_scenario.OrganizerId] = NoConnection;
        await _scenario.JoinAsync(_playerId, Name);
        _scenario.Bot.MessageFailures.Clear();

        await _scenario.SendOutboxAsync();
        Assert.Single(_scenario.Bot.TextsTo(_scenario.OrganizerId));

        _scenario.Time.Advance(TimeSpan.FromMinutes(1));
        await _scenario.SendOutboxAsync();
        await _scenario.PressAsync(_scenario.OrganizerId, "Так");

        Assert.Equal(2, _scenario.Bot.TextsTo(_scenario.OrganizerId).Count);
        Assert.NotNull(await _scenario.FindMemberAsync(_playerId));
    }

    [Fact]
    public async Task Send_NoConnectionForPlayer_DeliversJoinResultLater()
    {
        await _scenario.ConnectAsync();
        await _scenario.JoinAsync(_playerId, Name);
        _scenario.Bot.MessageFailures[_playerId] = NoConnection;
        await _scenario.PressAsync(_scenario.OrganizerId, "Так");
        _scenario.Bot.MessageFailures.Clear();
        _scenario.Time.Advance(TimeSpan.FromMinutes(1));

        await _scenario.SendOutboxAsync();
        await _scenario.SendOutboxAsync();

        Assert.Equal(2, _scenario.Bot.TextsTo(_playerId).Count(text => text.StartsWith("Готово")));
        Assert.Equal(OutboxStatus.Sent, (await LoadAsync(OutboxKind.JoinResult)).Status);
    }

    [Fact]
    public async Task Send_UnconfirmedPollAndNoConnection_AsksOrganizerLater()
    {
        await _scenario.ConnectAsync();
        var game = Game.Create(
            _scenario.Group.Id,
            TelegramScenario.Kyiv("2026-01-19T20:00"),
            _scenario.Time.GetUtcNow());
        await _scenario.SaveAsync(game, GamePoll.Start(game, _scenario.Time.GetUtcNow()));
        _scenario.Time.Advance(GamePoll.SendingTimeout);
        _scenario.Bot.MessageFailures[_scenario.OrganizerId] = NoConnection;
        await _scenario.SendDuePollsAsync();
        _scenario.Bot.MessageFailures.Clear();
        _scenario.Time.Advance(TimeSpan.FromMinutes(1));

        await _scenario.SendDuePollsAsync();

        Assert.Contains("/poll", _scenario.Bot.LastMessageTo(_scenario.OrganizerId).Text);
        Assert.Equal(OutboxStatus.Sent, (await LoadAsync(OutboxKind.PollCheck)).Status);
    }

    [Fact]
    public async Task Send_NoConnectionForDay_StopsAndKeepsReason()
    {
        await QueueAsync();
        _scenario.Bot.MessageFailures[_playerId] = NoConnection;
        await _scenario.SendOutboxAsync();
        _scenario.Time.Advance(TimeSpan.FromHours(24));
        _scenario.Bot.MessageFailures.Clear();

        await _scenario.SendOutboxAsync();

        var message = await LoadAsync(OutboxKind.JoinResult);
        Assert.Equal((OutboxStatus.Expired, 1, "No connection"), (message.Status, message.AttemptCount, message.Reason));
        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task Send_BlockedBot_DoesNotRepeat()
    {
        await QueueAsync();
        _scenario.Bot.MessageFailures[_playerId] = new ApiRequestException("Forbidden", 403);
        await _scenario.SendOutboxAsync();
        _scenario.Time.Advance(TimeSpan.FromHours(1));

        await _scenario.SendOutboxAsync();

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(OutboxStatus.Rejected, (await LoadAsync(OutboxKind.JoinResult)).Status);
    }

    [Fact]
    public async Task Send_UnknownDelivery_DoesNotRepeat()
    {
        await QueueAsync();
        _scenario.Bot.MessageFailures[_playerId] = new RequestException("Timed out", new TaskCanceledException());
        await _scenario.SendOutboxAsync();
        _scenario.Bot.MessageFailures.Clear();
        _scenario.Time.Advance(TimeSpan.FromHours(1));

        await _scenario.SendOutboxAsync();

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(OutboxStatus.Unconfirmed, (await LoadAsync(OutboxKind.JoinResult)).Status);
    }

    [Fact]
    public async Task Send_ProcessStoppedWhileSending_DoesNotRepeat()
    {
        await _scenario.ConnectAsync();
        var message = CreateMessage(_playerId);
        message.StartAttempt(_scenario.Time.GetUtcNow());
        await _scenario.SaveAsync(message);
        await _scenario.SendOutboxAsync();
        Assert.Equal(OutboxStatus.Sending, (await LoadAsync(OutboxKind.JoinResult)).Status);
        _scenario.Time.Advance(OutboxMessage.SendingTimeout);

        await _scenario.SendOutboxAsync();

        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(OutboxStatus.Unconfirmed, (await LoadAsync(OutboxKind.JoinResult)).Status);
    }

    [Fact]
    public async Task Send_TooManyRequests_HoldsAllMessagesAsLongAsTelegramAsks()
    {
        var otherId = TelegramScenario.NewTelegramId();
        await QueueAsync();
        _scenario.Time.Advance(TimeSpan.FromSeconds(1));
        await _scenario.SaveAsync(CreateMessage(otherId));
        _scenario.Bot.MessageFailures[_playerId] = new ApiRequestException(
            "Too Many Requests",
            429,
            new ResponseParameters { RetryAfter = 600 });
        await _scenario.SendOutboxAsync();
        _scenario.Bot.MessageFailures.Clear();
        _scenario.Time.Advance(TimeSpan.FromSeconds(599));
        await _scenario.SendOutboxAsync();
        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Empty(_scenario.Bot.TextsTo(otherId));
        _scenario.Time.Advance(TimeSpan.FromSeconds(1));

        await _scenario.SendOutboxAsync();

        Assert.Equal(2, _scenario.Bot.TextsTo(_playerId).Count);
        Assert.Single(_scenario.Bot.TextsTo(otherId));
    }

    [Fact]
    public async Task Send_ConcurrentRuns_DeliverOnce()
    {
        await QueueAsync();

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _scenario.SendOutboxAsync()));

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _scenario.DisposeAsync().AsTask();

    private async Task QueueAsync()
    {
        await _scenario.ConnectAsync();
        await _scenario.SaveAsync(CreateMessage(_playerId));
    }

    private OutboxMessage CreateMessage(long chatId) => OutboxMessage.Create(
        _scenario.Group.Id,
        OutboxKind.JoinResult,
        chatId,
        "Text",
        _scenario.Time.GetUtcNow());

    private async Task<OutboxMessage> LoadAsync(OutboxKind kind) =>
        (await _scenario.LoadOutboxAsync()).Single(message => message.Kind == kind);
}
