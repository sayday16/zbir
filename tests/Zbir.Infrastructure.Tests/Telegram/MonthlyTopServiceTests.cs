using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Outbox;
using Zbir.Infrastructure.Telegram;
using Game = Zbir.Domain.Games.Game;

namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class MonthlyTopServiceTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private static readonly DateOnly January = new(2026, 1, 1);

    private readonly TelegramScenario _scenario = new(postgres);

    private Member[] _players = [];

    public async Task InitializeAsync()
    {
        await _scenario.ConnectAsync();
        _players =
        [
            .. new[] { "Андрій", "Богдан", "Віктор", "Григорій", "Данило", "Захар" }.Select(name => Member.Create(
                _scenario.Group.Id,
                name,
                _scenario.Time.GetUtcNow()))
        ];
        await _scenario.SaveAsync([.. _players]);
        SetTime("2026-02-01T12:00");
    }

    public Task DisposeAsync() => _scenario.DisposeAsync().AsTask();

    [Fact]
    public async Task SendDue_PlayedMonth_WritesTopToGroupChat()
    {
        await PlayAsync("2026-01-12T20:00", [0, 0, 0, 1, 1, 2]);
        await PlayAsync("2026-01-19T20:00", [3]);

        await SendDueAsync();

        Assert.Equal(
            "Топ-3 за січень 2026\n\n"
            + "Голи:\n1. Андрій: 3\n2. Богдан: 2\n3. Віктор, Григорій: 1\n\n"
            + "Перемоги:\n1. Андрій, Богдан, Віктор: 6",
            Assert.Single(TopTexts()));
        Assert.Equal(OutboxStatus.Sent, (await LoadMessageAsync())?.Status);
    }

    [Fact]
    public async Task SendDue_SharedPlaces_SkipFollowingPlacesAndShowEveryone()
    {
        await PlayAsync("2026-01-12T20:00", [0, 0, 1, 1, 2, 3, 4]);

        await SendDueAsync();

        Assert.Contains("Голи:\n1. Андрій, Богдан: 2\n3. Віктор, Григорій, Данило: 1\n\n", Assert.Single(TopTexts()));
    }

    [Fact]
    public async Task SendDue_FourthPlace_IsNotShown()
    {
        await PlayAsync("2026-01-12T20:00", [0, 0, 0, 0, 1, 1, 1, 2, 2, 3]);

        await SendDueAsync();

        var goals = Assert.Single(TopTexts()).Split("\n\n")[1];
        Assert.Equal("Голи:\n1. Андрій: 4\n2. Богдан: 3\n3. Віктор: 2", goals);
    }

    [Fact]
    public async Task SendDue_GamesAroundMidnight_FollowKyivTime()
    {
        await PlayAsync("2025-12-31T23:30", [0]);
        await PlayAsync("2026-01-01T00:30", [1]);
        await PlayAsync("2026-01-31T23:30", [2]);
        await PlayAsync("2026-02-01T00:30", [3]);

        await SendDueAsync();

        Assert.Contains("Голи:\n1. Богдан, Віктор: 1\n\n", Assert.Single(TopTexts()));
    }

    [Fact]
    public async Task SendDue_NoMatchesInMonth_IsSilent()
    {
        await PlayAsync("2025-12-30T20:00", [0]);
        await PlayAsync("2026-02-01T10:00", [0]);
        await _scenario.SaveAsync(Game.Create(
            _scenario.Group.Id,
            TelegramScenario.Kyiv("2026-01-12T20:00"),
            _scenario.Time.GetUtcNow()));

        await SendDueAsync();

        Assert.Empty(TopTexts());
        Assert.Null(await LoadMessageAsync());
    }

    [Fact]
    public async Task SendDue_BeforeNoon_Waits()
    {
        await PlayAsync("2026-01-12T20:00", [0]);
        SetTimeBack("2026-02-01T11:59");
        await SendDueAsync();
        Assert.Empty(TopTexts());
        SetTime("2026-02-01T12:00");

        await SendDueAsync();

        Assert.Single(TopTexts());
    }

    [Theory]
    [InlineData("2026-02-01T20:59", 1)]
    [InlineData("2026-02-01T21:00", 0)]
    [InlineData("2026-02-02T12:00", 0)]
    public async Task SendDue_WorkerStartedLate_SendsOnlyTheSameDay(string startedAt, int expectedCount)
    {
        await PlayAsync("2026-01-12T20:00", [0]);
        SetTime(startedAt);

        await SendDueAsync();

        Assert.Equal(expectedCount, TopTexts().Count);
    }

    [Fact]
    public async Task SendDue_RepeatedRuns_SendOnce()
    {
        await PlayAsync("2026-01-12T20:00", [0]);
        await SendDueAsync();
        await PlayAsync("2026-01-19T20:00", [1, 1]);
        _scenario.Time.Advance(TimeSpan.FromHours(1));

        await SendDueAsync();

        Assert.Single(TopTexts());
    }

    [Fact]
    public async Task SendDue_ConcurrentRuns_SendOnce()
    {
        await PlayAsync("2026-01-12T20:00", [0]);

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendDueAsync()));

        Assert.Single(TopTexts());
    }

    [Fact]
    public async Task SendDue_NextMonth_SendsAgain()
    {
        await PlayAsync("2026-01-12T20:00", [0]);
        await PlayAsync("2026-02-09T20:00", [1]);
        await SendDueAsync();
        SetTime("2026-03-01T12:00");

        await SendDueAsync();

        Assert.Equal(
            ["Топ-3 за січень 2026", "Топ-3 за лютий 2026"],
            TopTexts().Select(text => text.Split('\n')[0]));
    }

    [Fact]
    public async Task SendDue_UnknownDelivery_DoesNotRepeat()
    {
        await PlayAsync("2026-01-12T20:00", [0]);
        _scenario.Bot.MessageFailures[_scenario.ChatId] =
            new RequestException("Timed out", new TaskCanceledException());
        await SendDueAsync();
        _scenario.Bot.MessageFailures.Clear();
        _scenario.Time.Advance(TimeSpan.FromHours(1));

        await SendDueAsync();

        Assert.Single(TopTexts());
        Assert.Equal(OutboxStatus.Unconfirmed, (await LoadMessageAsync())?.Status);
    }

    [Fact]
    public async Task SendDue_ProcessStoppedWhileSending_DoesNotRepeat()
    {
        await PlayAsync("2026-01-12T20:00", [0]);
        await QueueDueAsync();
        await using (var dbContext = postgres.CreateContext())
        {
            var message = await dbContext.OutboxMessages.SingleAsync(
                message => message.GroupId == _scenario.Group.Id && message.StatisticsMonth == January);
            message.StartAttempt(_scenario.Time.GetUtcNow());
            await dbContext.SaveChangesAsync();
        }

        _scenario.Time.Advance(OutboxMessage.SendingTimeout);

        await SendDueAsync();

        Assert.Empty(TopTexts());
        Assert.Equal(OutboxStatus.Unconfirmed, (await LoadMessageAsync())?.Status);
    }

    [Fact]
    public async Task SendDue_NoConnection_SendsLaterTheSameDay()
    {
        await PlayAsync("2026-01-12T20:00", [0]);
        FailWithoutConnection();
        await SendDueAsync();
        _scenario.Bot.MessageFailures.Clear();
        _scenario.Time.Advance(TimeSpan.FromMinutes(1));

        await SendDueAsync();
        await SendDueAsync();

        Assert.Equal(2, TopTexts().Count);
        Assert.Equal(OutboxStatus.Sent, (await LoadMessageAsync())?.Status);
    }

    [Fact]
    public async Task SendDue_NoConnectionUntilEvening_Expires()
    {
        await PlayAsync("2026-01-12T20:00", [0]);
        FailWithoutConnection();
        await SendDueAsync();
        _scenario.Bot.MessageFailures.Clear();
        SetTime("2026-02-01T21:00");

        await SendDueAsync();

        Assert.Single(TopTexts());
        Assert.Equal(OutboxStatus.Expired, (await LoadMessageAsync())?.Status);
    }

    [Fact]
    public async Task SendDue_ChatBecameSupergroup_SendsToNewChat()
    {
        var newChatId = -TelegramScenario.NewTelegramId();
        await PlayAsync("2026-01-12T20:00", [0]);
        _scenario.Bot.MessageFailures[_scenario.ChatId] = new ApiRequestException(
            "Bad Request: group chat was upgraded to a supergroup chat",
            400,
            new ResponseParameters { MigrateToChatId = newChatId });
        await SendDueAsync();
        _scenario.Time.Advance(TimeSpan.FromMinutes(1));

        await SendDueAsync();

        Assert.Single(TopTexts());
        Assert.StartsWith("Топ-3", Assert.Single(_scenario.Bot.TextsTo(newChatId)));
    }

    [Fact]
    public async Task SendDue_RestoredDatabase_DoesNotRepeat()
    {
        await PlayAsync("2026-01-12T20:00", [0]);
        await using (var scope = _scenario.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<RestoredDataService>()
                .AssumeEverythingSentAsync(CancellationToken.None);
        }

        await SendDueAsync();

        Assert.Empty(TopTexts());
        Assert.Equal(OutboxStatus.Unconfirmed, (await LoadMessageAsync())?.Status);
    }

    [Fact]
    public async Task Save_SecondMessageForMonth_IsRejectedByDatabase()
    {
        await _scenario.SaveAsync(CreateMessage());

        await Assert.ThrowsAsync<DbUpdateException>(() => _scenario.SaveAsync(CreateMessage()));
    }

    private OutboxMessage CreateMessage() => OutboxMessage.CreateForMonth(
        _scenario.Group.Id,
        _scenario.ChatId,
        "Text",
        January,
        _scenario.Time.GetUtcNow());

    private void FailWithoutConnection() => _scenario.Bot.MessageFailures[_scenario.ChatId] = new RequestException(
        "No connection",
        new HttpRequestException(HttpRequestError.ConnectionError, "No connection"));

    private void SetTime(string localTime) => _scenario.Time.SetUtcNow(TelegramScenario.Kyiv(localTime));

    private void SetTimeBack(string localTime) => _scenario.Time.AdjustTime(TelegramScenario.Kyiv(localTime));

    private List<string> TopTexts() =>
        [.. _scenario.Bot.TextsTo(_scenario.ChatId).Where(text => text.StartsWith("Топ-3"))];

    private async Task<OutboxMessage?> LoadMessageAsync() =>
        (await _scenario.LoadOutboxAsync()).SingleOrDefault(message => message.Kind == OutboxKind.MonthlyTop);

    private async Task SendDueAsync()
    {
        await QueueDueAsync();
        await _scenario.SendOutboxAsync();
    }

    private async Task QueueDueAsync()
    {
        await using var scope = _scenario.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MonthlyTopService>().QueueDueAsync(CancellationToken.None);
    }

    private async Task PlayAsync(string startsAt, int[] scorers)
    {
        var start = TelegramScenario.Kyiv(startsAt);
        var game = Game.Create(_scenario.Group.Id, start, start);
        Member[] first = [_players[0], _players[1], _players[2]];
        Member[] second = [_players[3], _players[4], _players[5]];
        game.SetTeams([first, second]);
        var matches = scorers.Select((scorer, index) => Match.RecordPlayed(
            game,
            index + 1,
            game.Teams.Single(team => team.Number == 1),
            game.Teams.Single(team => team.Number == 2),
            new MatchReport(
                first,
                second,
                [new ReportedGoal(_players[scorer].Id)],
                TimeSpan.FromMinutes(1))));
        await _scenario.SaveAsync([game, .. matches]);
    }
}
