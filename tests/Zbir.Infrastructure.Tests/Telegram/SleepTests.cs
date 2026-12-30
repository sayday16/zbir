using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot.Exceptions;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;
using Zbir.Domain.Outbox;
using Zbir.Domain.Payments;
using Zbir.Domain.Reminders;
using Zbir.Infrastructure.Jobs;
using Game = Zbir.Domain.Games.Game;

namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class SleepTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly TelegramScenario _scenario = new(postgres);
    private readonly long _playerId = TelegramScenario.NewTelegramId();

    [Theory]
    [InlineData("2026-01-18T15:01")]
    [InlineData("2026-01-19T19:59")]
    public async Task Poll_AppSleptAtItsTime_IsSentOnceAfterWakingUp(string wakesAt)
    {
        await _scenario.ConnectAsync();
        await _scenario.AddScheduleAsync();

        await WakeAsync(wakesAt);
        await WakeAsync(wakesAt);

        Assert.Single(_scenario.Polls);
    }

    [Fact]
    public async Task Poll_AppSleptUntilGame_IsNotSent()
    {
        await _scenario.ConnectAsync();
        await _scenario.AddScheduleAsync();
        await WakeAsync("2026-01-18T15:01");

        await WakeAsync("2026-01-19T20:00");

        Assert.Single(_scenario.Polls);
    }

    [Fact]
    public async Task Poll_NoConnection_IsTriedAgainWithoutNewRequest()
    {
        await _scenario.ConnectAsync();
        await _scenario.AddScheduleAsync();
        _scenario.Bot.PollFailure = NoConnection;

        var nextRunAt = await WakeAsync("2026-01-18T15:01");
        _scenario.Bot.PollFailure = null;
        _scenario.Time.SetUtcNow(nextRunAt!.Value);
        await RunAsync();

        Assert.Equal(TelegramScenario.Kyiv("2026-01-18T15:06"), nextRunAt);
        Assert.NotNull(_scenario.Bot.LastPollIdIn(_scenario.ChatId));
    }

    [Theory]
    [InlineData("2026-01-20T13:01")]
    [InlineData("2026-01-20T20:58")]
    public async Task Reminder_AppSleptAtItsTime_IsSentOnceWithFreshDebt(string wakesAt)
    {
        await AddDebtorAsync();
        _scenario.Statement.Add(
            "Від: Андрій Тестовий",
            amountKopecks: 1000,
            occurredAt: TelegramScenario.Kyiv("2026-01-20T09:00"));

        await WakeAsync(wakesAt);
        await WakeAsync(wakesAt);

        Assert.Contains("30 грн", Assert.Single(_scenario.Bot.TextsTo(_playerId)));
    }

    [Fact]
    public async Task Reminder_AppSleptUntilEvening_IsSkipped()
    {
        await AddDebtorAsync();

        await WakeAsync("2026-01-20T21:01");

        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task Reminder_BankDoesNotAnswer_IsSentAfterRetry()
    {
        await AddDebtorAsync();
        _scenario.Statement.Failure = new HttpRequestException("No connection");
        await WakeAsync("2026-01-20T13:01");
        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
        _scenario.Statement.Failure = null;

        await WakeAsync("2026-01-20T14:01");

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    [Theory]
    [InlineData("2026-02-01T12:01", 1)]
    [InlineData("2026-02-01T20:58", 1)]
    [InlineData("2026-02-01T21:01", 0)]
    public async Task MonthlyTop_AppSleptAtItsTime_IsSentOnceUntilEvening(string wakesAt, int expected)
    {
        await _scenario.ConnectAsync();
        await PlayAsync("2026-01-19T20:00");

        await WakeAsync(wakesAt);
        await WakeAsync(wakesAt);

        Assert.Equal(
            expected,
            _scenario.Bot.TextsTo(_scenario.ChatId).Count(text => text.StartsWith("Топ-3", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Message_ProcessKilledWhileSending_IsNeverRepeated()
    {
        await _scenario.ConnectAsync();
        await _scenario.SaveAsync(CreateMessage());
        _scenario.Bot.MessageFailures[_playerId] = new InvalidOperationException("The process is killed");
        await WakeAsync("2026-01-18T16:01");
        _scenario.Bot.MessageFailures.Clear();

        var nextRunAt = await WakeAsync("2026-01-18T16:02");
        await WakeAsync("2026-01-18T16:06");
        await WakeAsync("2026-01-18T17:01");

        Assert.Equal(TelegramScenario.Kyiv("2026-01-18T16:06"), nextRunAt);
        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(OutboxStatus.Unconfirmed, (await LoadPlayerMessageAsync()).Status);
    }

    [Fact]
    public async Task Message_NotDelivered_SetsTimeOfNextRun()
    {
        await _scenario.ConnectAsync();
        await _scenario.SaveAsync(CreateMessage());
        _scenario.Bot.MessageFailures[_playerId] = NoConnection;

        var nextRunAt = await WakeAsync("2026-01-18T16:01");

        Assert.Equal(TelegramScenario.Kyiv("2026-01-18T16:02"), nextRunAt);
    }

    [Fact]
    public async Task NothingToDo_AppStaysQuiet()
    {
        await _scenario.ConnectAsync();

        Assert.Null(await WakeAsync("2026-01-18T16:01"));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _scenario.DisposeAsync();
        await _scenario.QueryAsync(dbContext => dbContext.JarConnections
            .Where(jar => jar.GroupId == _scenario.Group.Id)
            .ExecuteDeleteAsync());
        await _scenario.QueryAsync(dbContext => dbContext.Groups
            .Where(group => group.Id == _scenario.Group.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(group => group.TelegramChatId, (long?)null)));
    }

    private static RequestException NoConnection => new(
        "No connection",
        new HttpRequestException(HttpRequestError.ConnectionError, "No connection"));

    private async Task<DateTimeOffset?> WakeAsync(string localTime)
    {
        await _scenario.RestartAsync();
        _scenario.Time.SetUtcNow(TelegramScenario.Kyiv(localTime));

        return await RunAsync();
    }

    private async Task<DateTimeOffset?> RunAsync()
    {
        await _scenario.Services.GetRequiredService<DuePaymentsJob>().RunAsync(CancellationToken.None);

        return await _scenario.Services.GetRequiredService<DueMessagesJob>().RunAsync(CancellationToken.None);
    }

    private async Task AddDebtorAsync()
    {
        await _scenario.ConnectAsync();
        var now = _scenario.Time.GetUtcNow();
        var member = Member.Create(_scenario.Group.Id, "Андрій Тестовий", now);
        member.LinkTelegram(_playerId);
        await _scenario.SaveAsync(
            member,
            JarConnection.Create($"test-jar-{Guid.NewGuid()}", member, now),
            LedgerEntry.Charge(member, 4000, now),
            ReminderSchedule.Create(_scenario.Group.Id, DayOfWeek.Tuesday, new TimeOnly(13, 0), now));
    }

    private async Task PlayAsync(string startsAt)
    {
        var start = TelegramScenario.Kyiv(startsAt);
        Member[] players =
        [
            Member.Create(_scenario.Group.Id, "Андрій", start),
            Member.Create(_scenario.Group.Id, "Богдан", start)
        ];
        var game = Game.Create(_scenario.Group.Id, start, start);
        game.SetTeams([[players[0]], [players[1]]]);
        var match = Match.RecordPlayed(
            game,
            1,
            game.Teams.Single(team => team.Number == 1),
            game.Teams.Single(team => team.Number == 2),
            new MatchReport(
                [players[0]],
                [players[1]],
                [new ReportedGoal(players[0].Id)],
                TimeSpan.FromMinutes(1)));
        await _scenario.SaveAsync([.. players, game, match]);
    }

    private OutboxMessage CreateMessage() => OutboxMessage.Create(
        _scenario.Group.Id,
        OutboxKind.JoinResult,
        _playerId,
        "Test",
        _scenario.Time.GetUtcNow());

    private async Task<OutboxMessage> LoadPlayerMessageAsync() =>
        (await _scenario.LoadOutboxAsync()).Single(message => message.ChatId == _playerId);
}
