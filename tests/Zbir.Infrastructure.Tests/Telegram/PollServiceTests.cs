using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot.Exceptions;
using Zbir.Domain.Games;
using Zbir.Domain.Polls;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class PollServiceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly TelegramScenario _scenario = new(postgres);
    private readonly long _playerId = TelegramScenario.NewTelegramId();

    [Fact]
    public async Task SendDue_SundayAfternoon_SendsOnePublicPollToGroup()
    {
        await StartAsync();

        await _scenario.SendDuePollsAsync();
        _scenario.Time.Advance(TimeSpan.FromMinutes(1));
        await _scenario.SendDuePollsAsync();

        var poll = Assert.Single(_scenario.Polls);
        Assert.Equal(_scenario.ChatId, poll.ChatId.Identifier);
        Assert.False(poll.IsAnonymous);
        Assert.Equal(["+", "-"], poll.Options.Select(option => option.Text));
        Assert.Equal("Гра: понеділок, 19.01 о 20:00. Будеш?", poll.Question);
        Assert.Equal(TelegramScenario.Kyiv("2026-01-19T20:00"), (await LoadGameAsync()).StartsAt);
    }

    [Fact]
    public async Task SendDue_BeforePollTime_SendsNothing()
    {
        await StartAsync();
        _scenario.Time.AdjustTime(TelegramScenario.Kyiv("2026-01-18T14:59"));

        await _scenario.SendDuePollsAsync();

        Assert.Empty(_scenario.Polls);
    }

    [Fact]
    public async Task SendDue_ConcurrentRuns_SendOnePoll()
    {
        await StartAsync();

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _scenario.SendDuePollsAsync()));

        Assert.Single(_scenario.Polls);
    }

    [Fact]
    public async Task SendDue_GameAlreadyAdded_UsesIt()
    {
        await StartAsync();
        var game = Game.Create(
            _scenario.Group.Id,
            TelegramScenario.Kyiv("2026-01-19T20:00"),
            _scenario.Time.GetUtcNow());
        await _scenario.SaveAsync(game);

        await _scenario.SendDuePollsAsync();

        Assert.Equal(game.Id, (await LoadGameAsync()).Id);
    }

    [Fact]
    public async Task SendDue_UnknownDelivery_DoesNotRepeatUntilOrganizerAsks()
    {
        await StartAsync();
        _scenario.Bot.PollFailure = new RequestException("Request timed out", new TaskCanceledException());
        await _scenario.SendDuePollsAsync();
        _scenario.Bot.PollFailure = null;

        await _scenario.SendDuePollsAsync();
        Assert.Single(_scenario.Polls);
        Assert.Contains("/poll", _scenario.Bot.LastMessageTo(_scenario.OrganizerId).Text);

        await _scenario.WriteToGroupAsync(_scenario.OrganizerId, "/poll");
        Assert.Equal(2, _scenario.Polls.Count);
        Assert.Equal(GamePollStatus.Sent, (await LoadPollAsync())?.Status);
    }

    [Fact]
    public async Task SendDue_ProcessStoppedWhileSending_DoesNotRepeat()
    {
        await StartAsync();
        var game = Game.Create(
            _scenario.Group.Id,
            TelegramScenario.Kyiv("2026-01-19T20:00"),
            _scenario.Time.GetUtcNow());
        await _scenario.SaveAsync(game, GamePoll.Start(game, _scenario.Time.GetUtcNow()));
        _scenario.Time.Advance(GamePoll.SendingTimeout);

        await _scenario.SendDuePollsAsync();

        Assert.Empty(_scenario.Polls);
        Assert.Equal(GamePollStatus.Unconfirmed, (await LoadPollAsync())?.Status);
    }

    [Fact]
    public async Task Restored_BackupWithoutPoll_AsksOrganizerInsteadOfRepeating()
    {
        await StartAsync();
        await AssumeEverythingSentAsync();
        await AssumeEverythingSentAsync();

        await _scenario.SendDuePollsAsync();
        Assert.Empty(_scenario.Polls);
        Assert.Contains("/poll", _scenario.Bot.LastMessageTo(_scenario.OrganizerId).Text);

        await _scenario.WriteToGroupAsync(_scenario.OrganizerId, "/poll");
        Assert.Single(_scenario.Polls);
    }

    [Fact]
    public async Task Restored_BackupWithPoll_KeepsIt()
    {
        await StartAsync();
        await _scenario.SendDuePollsAsync();

        await AssumeEverythingSentAsync();

        Assert.Equal(GamePollStatus.Sent, (await LoadPollAsync())?.Status);
    }

    [Theory]
    [MemberData(nameof(CertainFailures))]
    public async Task SendDue_CertainlyNotDelivered_TriesAgain(Exception failure)
    {
        await StartAsync();
        _scenario.Bot.PollFailure = failure;
        await _scenario.SendDuePollsAsync();
        Assert.Null(await LoadPollAsync());
        _scenario.Bot.PollFailure = null;

        await _scenario.SendDuePollsAsync();

        Assert.Equal(GamePollStatus.Sent, (await LoadPollAsync())?.Status);
    }

    [Fact]
    public async Task Poll_NotOrganizer_SendsNothing()
    {
        await StartAsync();

        await _scenario.WriteToGroupAsync(_playerId, "/poll");

        Assert.Empty(_scenario.Polls);
    }

    [Fact]
    public async Task Vote_ChangedAndRetracted_KeepsOnlyLastAnswer()
    {
        await StartAsync();
        await _scenario.SendDuePollsAsync();

        await _scenario.VoteAsync(_playerId, 0);
        await _scenario.VoteAsync(_playerId, 0);
        Assert.True((await LoadVoteAsync())?.WillCome);

        await _scenario.VoteAsync(_playerId, 1);
        Assert.False((await LoadVoteAsync())?.WillCome);

        await _scenario.VoteAsync(_playerId);
        Assert.Null(await LoadVoteAsync());
    }

    [Fact]
    public async Task Vote_Plus_DoesNotCreateDebt()
    {
        await StartAsync();
        await _scenario.JoinAsync(_scenario.OrganizerId, "Організатор Тестовий");
        await _scenario.SendDuePollsAsync();

        await _scenario.VoteAsync(_scenario.OrganizerId, 0);

        Assert.False(await _scenario.QueryAsync(dbContext => dbContext.LedgerEntries.AnyAsync(
            entry => entry.GroupId == _scenario.Group.Id)));
    }

    public static TheoryData<Exception> CertainFailures() =>
    [
        new ApiRequestException("Too Many Requests", 429),
        new RequestException(
            "No connection",
            new HttpRequestException(HttpRequestError.ConnectionError, "No connection"))
    ];

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _scenario.DisposeAsync().AsTask();

    private async Task StartAsync()
    {
        await _scenario.ConnectAsync();
        await _scenario.AddScheduleAsync();
    }

    private async Task AssumeEverythingSentAsync()
    {
        await using var scope = _scenario.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RestoredDataService>()
            .AssumeEverythingSentAsync(CancellationToken.None);
    }

    private Task<Game> LoadGameAsync() => _scenario.QueryAsync(
        dbContext => dbContext.Games.SingleAsync(game => game.GroupId == _scenario.Group.Id));

    private Task<GamePoll?> LoadPollAsync() => _scenario.QueryAsync(
        dbContext => dbContext.GamePolls.SingleOrDefaultAsync(poll => poll.GroupId == _scenario.Group.Id));

    private Task<PollVote?> LoadVoteAsync() => _scenario.QueryAsync(
        dbContext => dbContext.PollVotes.SingleOrDefaultAsync(vote => vote.TelegramUserId == _playerId));
}
