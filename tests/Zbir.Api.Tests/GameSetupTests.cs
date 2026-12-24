using System.Net;
using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Groups;
using Zbir.Domain.Polls;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class GameSetupTests(ApiFixture api) : IAsyncLifetime
{
    private readonly ApiScenario _scenario = new(api);
    private Member[] _players = [];
    private string _path = string.Empty;
    private Guid _gameId;

    public async Task InitializeAsync()
    {
        await _scenario.StartAsync();
        _players = await _scenario.AddPlayersAsync(8);
        await UseGameAsync(ApiFixture.Now);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Teams_SetAgainWithAnotherCount_ReplacesLineups()
    {
        await SetTeamsAsync([[0, 1], [2, 3], [4, 5], [6, 7]]);

        var state = await SetTeamsAsync([[7, 1], [2], [4, 0]]);

        Assert.Equal([1, 2, 3], state.Teams.Select(team => team.Number));
        Assert.Equal(Ids(1, 7), state.Teams[0].MemberIds.ToHashSet());
        Assert.Equal(Ids(2), state.Teams[1].MemberIds.ToHashSet());
        Assert.Equal(Ids(0, 4), state.Teams[2].MemberIds.ToHashSet());
        Assert.Equal(new TeamPair(state.Teams[0].Id, state.Teams[1].Id), state.NextPair);
        Assert.Equal(4, (await SetTeamsAsync([[0, 1], [2, 3], [4, 5], [6, 7]])).Teams.Count);
        Assert.Equal(2, (await SetTeamsAsync([[0, 1, 2, 3], [4, 5, 6, 7]])).Teams.Count);
    }

    [Fact]
    public async Task Teams_PreviousGame_IsSuggested()
    {
        await SetTeamsAsync([[0, 1], [2, 3], [4, 5]]);
        await UseGameAsync(ApiFixture.Now.AddDays(7));

        var state = await _scenario.SendAsync(_players[0], HttpMethod.Get, _path);

        Assert.Empty(state.Teams);
        Assert.Equal([Ids(0, 1), Ids(2, 3), Ids(4, 5)], state.PreviousLineups.Select(lineup => lineup.ToHashSet()));
    }

    [Fact]
    public async Task Teams_WrongLineups_AreRejected()
    {
        await AssertTeamsErrorAsync(HttpStatusCode.BadRequest, GameErrors.TeamCount, [Lineup(0)]);
        await AssertTeamsErrorAsync(
            HttpStatusCode.BadRequest,
            GameErrors.PlayerInTwoTeams,
            [Lineup(0), Lineup(1), Lineup(0)]);
        await AssertTeamsErrorAsync(
            HttpStatusCode.BadRequest,
            GameErrors.MemberNotFound,
            [Lineup(0), Lineup(1), [Guid.NewGuid()]]);
    }

    [Fact]
    public async Task Request_WithoutRequiredField_IsBadRequest()
    {
        var response = await _scenario.SendRawAsync(
            _scenario.Organizer,
            HttpMethod.Put,
            $"{_path}/teams",
            new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Attendance_ConfirmedTwiceThenRevoked_ChargesOnceAndReturnsMoney()
    {
        var body = new { memberIds = Lineup(0, 1) };
        await _scenario.SendAsync(_scenario.Organizer, HttpMethod.Post, $"{_path}/attendance", body);

        var state = await _scenario.SendAsync(_scenario.Organizer, HttpMethod.Post, $"{_path}/attendance", body);

        Assert.Equal(Ids(0, 1), state.Members.Where(member => member.HasAttended).Select(member => member.Id).ToHashSet());
        Assert.Equal(-2000, await GetBalanceAsync(_players[0]));

        await _scenario.SendAsync(
            _scenario.Organizer,
            HttpMethod.Delete,
            $"{_path}/attendance/{_players[0].Id}");

        Assert.Equal(0, await GetBalanceAsync(_players[0]));
        Assert.Equal(-2000, await GetBalanceAsync(_players[1]));
    }

    [Fact]
    public async Task Attendance_BeforeGame_IsRejected()
    {
        await UseGameAsync(ApiFixture.Now.AddMinutes(1));

        await _scenario.AssertErrorAsync(
            HttpStatusCode.Conflict,
            GameErrors.GameNotStarted,
            _scenario.Organizer,
            HttpMethod.Post,
            $"{_path}/attendance",
            new { memberIds = Lineup(0) });
        Assert.Equal(0, await GetBalanceAsync(_players[0]));
    }

    [Fact]
    public async Task Setup_NotOrganizer_IsForbidden()
    {
        (HttpMethod Method, string Path, object? Body)[] requests =
        [
            (HttpMethod.Put, "teams", new { lineups = new[] { Lineup(0), Lineup(1), Lineup(2) } }),
            (HttpMethod.Post, "attendance", new { memberIds = Lineup(0) }),
            (HttpMethod.Delete, $"attendance/{_players[0].Id}", null)
        ];

        foreach (var (method, path, body) in requests)
        {
            await _scenario.AssertErrorAsync(
                HttpStatusCode.Forbidden,
                GameErrors.OrganizerOnly,
                _players[0],
                method,
                $"{_path}/{path}",
                body);
        }
    }

    [Fact]
    public async Task Game_Votes_AreShownInMembers()
    {
        var game = await _scenario.QueryAsync(dbContext => dbContext.Games.SingleAsync(game => game.Id == _gameId));
        var poll = GamePoll.Start(game, ApiFixture.Now);
        await _scenario.SaveAsync(
            poll,
            PollVote.Create(poll, _players[0].TelegramUserId!.Value, true, ApiFixture.Now),
            PollVote.Create(poll, _players[1].TelegramUserId!.Value, false, ApiFixture.Now));

        var state = await _scenario.SendAsync(_players[0], HttpMethod.Get, _path);

        Assert.Equal(
            [true, false, null],
            _players[..3].Select(player => state.Members.Single(member => member.Id == player.Id).WillCome));
    }

    private async Task UseGameAsync(DateTimeOffset startsAt)
    {
        _gameId = (await _scenario.AddGameAsync(startsAt)).Id;
        _path = $"/api/games/{_gameId}";
    }

    private Task<GameState> SetTeamsAsync(int[][] lineups) => _scenario.SendAsync(
        _scenario.Organizer,
        HttpMethod.Put,
        $"{_path}/teams",
        new { lineups = lineups.Select(lineup => Lineup(lineup)) });

    private Task AssertTeamsErrorAsync(HttpStatusCode status, string code, Guid[][] lineups) =>
        _scenario.AssertErrorAsync(
            status,
            code,
            _scenario.Organizer,
            HttpMethod.Put,
            $"{_path}/teams",
            new { lineups });

    private Guid[] Lineup(params int[] indexes) => [.. indexes.Select(index => _players[index].Id)];

    private HashSet<Guid> Ids(params int[] indexes) => [.. Lineup(indexes)];

    private Task<long> GetBalanceAsync(Member member) => _scenario.QueryAsync(dbContext => dbContext.LedgerEntries
        .Where(entry => entry.MemberId == member.Id)
        .SumAsync(entry => entry.AmountKopecks));
}
