using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Telegram.Bot.Exceptions;
using Zbir.Domain.Groups;
using Zbir.Domain.Outbox;
using Zbir.Domain.Voting;
using Zbir.Infrastructure.Telegram;
using Game = Zbir.Domain.Games.Game;

namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class VotingMessageServiceTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string OpenedStart = "Обираємо гравця вечора!";

    private readonly TelegramScenario _scenario = new(postgres);

    private Member[] _players = [];
    private Game _game = null!;

    public async Task InitializeAsync()
    {
        await _scenario.ConnectAsync();
        _players =
        [
            .. new[] { "Андрій", "Богдан", "Віктор", "Григорій", "Данило" }.Select(name => Member.Create(
                _scenario.Group.Id,
                name,
                _scenario.Time.GetUtcNow()))
        ];
        _game = CreateGame("2026-01-19T20:00", presentCount: 5);
        await _scenario.SaveAsync([.. _players, _game]);
        SetTime("2026-01-19T22:00");
    }

    public Task DisposeAsync() => _scenario.DisposeAsync().AsTask();

    [Fact]
    public async Task Opened_AttendanceConfirmed_IsSentOnce()
    {
        await SendDueAsync();
        _scenario.Time.Advance(TimeSpan.FromHours(1));
        await SendDueAsync();

        var text = Assert.Single(VotingTexts());
        Assert.StartsWith($"{OpenedStart} Голосування триває до 20:00, 20.01.", text);
        Assert.Equal(OutboxStatus.Sent, (await LoadMessageAsync(OutboxKind.VotingOpened))?.Status);
    }

    [Fact]
    public async Task Opened_BeforeEndOfGame_Waits()
    {
        _scenario.Time.AdjustTime(TelegramScenario.Kyiv("2026-01-19T21:59"));
        await SendDueAsync();
        Assert.Empty(VotingTexts());
        SetTime("2026-01-19T22:00");

        await SendDueAsync();

        Assert.Single(VotingTexts());
    }

    [Fact]
    public async Task Opened_FewPresentPlayers_WaitsForAttendance()
    {
        await RevokeAsync(2, 3, 4);
        await SendDueAsync();
        Assert.Empty(VotingTexts());
        await ConfirmAsync(2);

        await SendDueAsync();

        Assert.Single(VotingTexts());
    }

    [Fact]
    public async Task Opened_ConcurrentRuns_SendOnce()
    {
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendDueAsync()));

        Assert.Single(VotingTexts());
    }

    [Fact]
    public async Task Result_VotingFinished_IsSentOnce()
    {
        await VoteAsync((0, 1), (2, 1), (1, 0), (3, 1));
        await SendDueAsync();
        SetTime("2026-01-20T19:59");
        await SendDueAsync();
        Assert.Single(VotingTexts());
        SetTime("2026-01-20T20:00");

        await SendDueAsync();
        await SendDueAsync();

        Assert.Equal("Гравець вечора: Богдан, 3 голоси.", VotingTexts()[^1]);
        Assert.Equal(2, VotingTexts().Count);
    }

    [Fact]
    public async Task Result_Draw_NamesEveryone()
    {
        await VoteAsync((0, 1), (1, 0), (2, 1), (3, 0), (4, 2));
        SetTime("2026-01-20T20:00");

        await SendDueAsync();

        Assert.Equal("Гравці вечора: Андрій, Богдан, по 2 голоси.", Assert.Single(VotingTexts()));
    }

    [Fact]
    public async Task Result_LessThanThreeVoters_IsSilent()
    {
        await VoteAsync((0, 1), (2, 1));
        SetTime("2026-01-20T20:00");

        await SendDueAsync();

        Assert.Empty(VotingTexts());
        Assert.Null(await LoadMessageAsync(OutboxKind.VotingResult));
    }

    [Theory]
    [InlineData("2026-01-20T20:59", 1)]
    [InlineData("2026-01-20T21:00", 0)]
    [InlineData("2026-01-21T20:00", 0)]
    public async Task Result_WorkerStartedLate_IsSentOnlyTheSameEvening(string startedAt, int expectedCount)
    {
        await VoteAsync((0, 1), (2, 1), (3, 1));
        SetTime(startedAt);

        await SendDueAsync();

        Assert.Equal(expectedCount, VotingTexts().Count);
    }

    [Fact]
    public async Task Opened_NoConnectionUntilEnd_Expires()
    {
        _scenario.Bot.MessageFailures[_scenario.ChatId] = new RequestException(
            "No connection",
            new HttpRequestException(HttpRequestError.ConnectionError, "No connection"));
        await SendDueAsync();
        _scenario.Bot.MessageFailures.Clear();
        SetTime("2026-01-20T20:00");

        await SendDueAsync();

        Assert.Single(VotingTexts());
        Assert.Equal(OutboxStatus.Expired, (await LoadMessageAsync(OutboxKind.VotingOpened))?.Status);
    }

    [Fact]
    public async Task Opened_UnknownDelivery_DoesNotRepeat()
    {
        _scenario.Bot.MessageFailures[_scenario.ChatId] =
            new RequestException("Timed out", new TaskCanceledException());
        await SendDueAsync();
        _scenario.Bot.MessageFailures.Clear();
        _scenario.Time.Advance(TimeSpan.FromHours(1));

        await SendDueAsync();

        Assert.Single(VotingTexts());
        Assert.Equal(OutboxStatus.Unconfirmed, (await LoadMessageAsync(OutboxKind.VotingOpened))?.Status);
    }

    [Fact]
    public async Task Opened_RestoredDatabase_DoesNotRepeat()
    {
        await using (var scope = _scenario.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<RestoredDataService>()
                .AssumeEverythingSentAsync(CancellationToken.None);
        }

        await SendDueAsync();

        Assert.Empty(VotingTexts());
        Assert.Equal(OutboxStatus.Unconfirmed, (await LoadMessageAsync(OutboxKind.VotingOpened))?.Status);
    }

    [Fact]
    public async Task Database_SecondMessageOfKind_IsRejected()
    {
        await _scenario.SaveAsync(CreateMessage(OutboxKind.VotingOpened), CreateMessage(OutboxKind.VotingResult));

        await AssertRejectedAsync(PostgresErrorCodes.UniqueViolation, CreateMessage(OutboxKind.VotingOpened));
    }

    [Fact]
    public async Task Database_SecondVoteOfPlayer_IsRejected()
    {
        await VoteAsync((0, 1));

        await AssertRejectedAsync(PostgresErrorCodes.UniqueViolation, CreateVote(0, 2));
    }

    [Fact]
    public async Task Database_VoteForSelf_IsRejected()
    {
        await VoteAsync((0, 1));
        await using var dbContext = postgres.CreateContext();

        var exception = await Assert.ThrowsAsync<PostgresException>(() => dbContext.PlayerVotes
            .Where(vote => vote.GameId == _game.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(vote => vote.CandidateId, vote => vote.VoterId)));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
    }

    [Fact]
    public async Task Database_VoteForMemberOfAnotherGroup_IsRejected()
    {
        var foreignGroup = Group.Create("Friday Futsal", _scenario.Time.GetUtcNow());
        var stranger = Member.Create(foreignGroup.Id, "Чужий", _scenario.Time.GetUtcNow());
        await _scenario.SaveAsync(foreignGroup, stranger);
        await VoteAsync((0, 1));
        await using var dbContext = postgres.CreateContext();

        var exception = await Assert.ThrowsAsync<PostgresException>(() => dbContext.PlayerVotes
            .Where(vote => vote.GameId == _game.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(vote => vote.CandidateId, stranger.Id)));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
    }

    private Game CreateGame(string startsAt, int presentCount)
    {
        var start = TelegramScenario.Kyiv(startsAt);
        var game = Game.Create(_scenario.Group.Id, start, start);

        foreach (var player in _players[..presentCount])
        {
            game.ConfirmAttendance(player, start);
        }

        return game;
    }

    private OutboxMessage CreateMessage(OutboxKind kind) =>
        OutboxMessage.CreateForVoting(_game, kind, _scenario.ChatId, "Text", _scenario.Time.GetUtcNow());

    private PlayerVote CreateVote(int voter, int candidate) => PlayerVote.Create(
        _game,
        _players[voter].Id,
        _players[candidate].Id,
        PlayerVoting.GetStart(_game.StartsAt));

    private Task VoteAsync(params (int Voter, int Candidate)[] votes) =>
        _scenario.SaveAsync([.. votes.Select(vote => CreateVote(vote.Voter, vote.Candidate))]);

    private Task RevokeAsync(params int[] players) => ChangeAttendanceAsync(game =>
    {
        foreach (var player in players)
        {
            game.RevokeAttendance(_players[player].Id);
        }
    });

    private Task ConfirmAsync(int player) =>
        ChangeAttendanceAsync(game => game.ConfirmAttendance(_players[player], _scenario.Time.GetUtcNow()));

    private async Task ChangeAttendanceAsync(Action<Game> change)
    {
        await using var dbContext = postgres.CreateContext();
        var game = await dbContext.Games.Include(game => game.Attendances).SingleAsync(game => game.Id == _game.Id);
        change(game);
        await dbContext.SaveChangesAsync();
    }

    private async Task AssertRejectedAsync(string sqlState, object entity)
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => _scenario.SaveAsync(entity));

        Assert.Equal(sqlState, (exception.InnerException as PostgresException)?.SqlState);
    }

    private void SetTime(string localTime) => _scenario.Time.SetUtcNow(TelegramScenario.Kyiv(localTime));

    private List<string> VotingTexts() =>
        [.. _scenario.Bot.TextsTo(_scenario.ChatId).Where(text => text.Contains("вечора"))];

    private async Task<OutboxMessage?> LoadMessageAsync(OutboxKind kind) =>
        (await _scenario.LoadOutboxAsync()).SingleOrDefault(message => message.Kind == kind);

    private async Task SendDueAsync()
    {
        await using (var scope = _scenario.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<VotingMessageService>()
                .QueueDueAsync(CancellationToken.None);
        }

        await _scenario.SendOutboxAsync();
    }
}
