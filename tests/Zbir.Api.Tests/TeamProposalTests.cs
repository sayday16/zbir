using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Polls;
using Zbir.Infrastructure.Balancing;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class TeamProposalTests(ApiFixture api) : IAsyncLifetime
{
    private readonly ApiScenario _scenario = new(api);
    private Member[] _players = [];
    private Game _game = null!;

    private string Path => $"/api/games/{_game.Id}/teams/proposal";

    public async Task InitializeAsync()
    {
        await _scenario.StartAsync();
        _players = await _scenario.AddPlayersAsync(8);
        _game = await _scenario.AddGameAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Propose_VotedAndChosenPlayers_AreSplitWithoutSaving()
    {
        await VoteAsync(coming: [0, 1, 2, 3], notComing: [4, 5]);

        var proposal = await ProposeAsync([[4], []]);

        Assert.Equal(Ids(0, 1, 2, 3, 4), proposal.Lineups.SelectMany(lineup => lineup).ToHashSet());
        Assert.Equal([2, 3], proposal.Lineups.Select(lineup => lineup.Count).Order());
        Assert.Empty((await _scenario.SendAsync(_players[0], HttpMethod.Get, $"/api/games/{_game.Id}")).Teams);
    }

    [Fact]
    public async Task Propose_StrongPlayers_AreSeparated()
    {
        await PlayPastMatchesAsync(winners: [0, 1], losers: [2, 3]);
        await VoteAsync(coming: [0, 1, 2, 3], notComing: []);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var proposal = await ProposeAsync([[], []]);

            Assert.All(
                proposal.Lineups,
                lineup => Assert.Single(lineup, id => id == _players[0].Id || id == _players[1].Id));
        }
    }

    [Fact]
    public async Task Propose_Response_HidesStrength()
    {
        await VoteAsync(coming: [0, 1, 2, 3], notComing: []);

        var json = await _scenario.SendAsync<JsonElement>(
            _scenario.Organizer,
            HttpMethod.Post,
            Path,
            new { lineups = new Guid[][] { [], [] } });

        Assert.Equal(["lineups"], json.EnumerateObject().Select(property => property.Name));
    }

    [Fact]
    public async Task Propose_WrongRequest_IsRejected()
    {
        await VoteAsync(coming: [0], notComing: [1, 2]);

        await AssertErrorAsync(HttpStatusCode.BadRequest, GameErrors.TooFewPlayers, [[], []]);
        await AssertErrorAsync(HttpStatusCode.BadRequest, GameErrors.TeamCount, [[]]);
        await AssertErrorAsync(HttpStatusCode.BadRequest, GameErrors.TeamCount, [[], [], [], [], []]);
        await AssertErrorAsync(
            HttpStatusCode.BadRequest,
            GameErrors.PlayerInTwoTeams,
            [[_players[3].Id], [_players[3].Id]]);
        await AssertErrorAsync(HttpStatusCode.BadRequest, GameErrors.MemberNotFound, [[Guid.NewGuid()], []]);
    }

    [Fact]
    public async Task Propose_NotOrganizer_IsForbidden()
    {
        await VoteAsync(coming: [0, 1, 2, 3], notComing: []);

        await AssertErrorAsync(HttpStatusCode.Forbidden, GameErrors.OrganizerOnly, [[], []], _players[0]);
    }

    [Fact]
    public async Task Propose_AfterFirstMatch_IsRejected()
    {
        await VoteAsync(coming: [0, 1, 2, 3], notComing: []);
        await using (var dbContext = api.Postgres.CreateContext())
        {
            var game = await dbContext.Games
                .Include(game => game.Teams)
                .Include(game => game.Players)
                .SingleAsync(game => game.Id == _game.Id);
            var members = await dbContext.Members
                .Where(member => member.GroupId == game.GroupId)
                .ToDictionaryAsync(member => member.Id);
            game.SetTeams([[members[_players[0].Id]], [members[_players[1].Id]]]);
            dbContext.Add(CreateMatch(game, 1, [members[_players[0].Id]], [members[_players[1].Id]]));
            await dbContext.SaveChangesAsync();
        }

        await AssertErrorAsync(HttpStatusCode.Conflict, GameErrors.ProposalLocked, [[], []]);
    }

    private async Task PlayPastMatchesAsync(int[] winners, int[] losers)
    {
        var game = Game.Create(_scenario.Group.Id, ApiFixture.Now.AddDays(-7), ApiFixture.Now.AddDays(-7));
        Member[] first = [.. winners.Select(index => _players[index])];
        Member[] second = [.. losers.Select(index => _players[index])];
        game.SetTeams([first, second]);
        await _scenario.SaveAsync(
            [game, .. Enumerable.Range(1, 6).Select(number => CreateMatch(game, number, first, second))]);
    }

    private static Match CreateMatch(Game game, int number, Member[] first, Member[] second) => Match.RecordPlayed(
        game,
        number,
        game.Teams.Single(team => team.Number == 1),
        game.Teams.Single(team => team.Number == 2),
        new MatchReport(
            first,
            second,
            [new ReportedGoal(first[number % first.Length].Id)],
            TimeSpan.FromMinutes(1)));

    private Task VoteAsync(int[] coming, int[] notComing)
    {
        var poll = GamePoll.Start(_game, ApiFixture.Now);

        return _scenario.SaveAsync(
        [
            poll,
            .. coming.Select(index => CreateVote(poll, index, willCome: true)),
            .. notComing.Select(index => CreateVote(poll, index, willCome: false))
        ]);
    }

    private PollVote CreateVote(GamePoll poll, int player, bool willCome) =>
        PollVote.Create(poll, _players[player].TelegramUserId!.Value, willCome, ApiFixture.Now);

    private Task<TeamProposal> ProposeAsync(int[][] chosen) => _scenario.SendAsync<TeamProposal>(
        _scenario.Organizer,
        HttpMethod.Post,
        Path,
        new { lineups = chosen.Select(lineup => lineup.Select(index => _players[index].Id)) });

    private Task AssertErrorAsync(HttpStatusCode status, string code, Guid[][] lineups, Member? caller = null) =>
        _scenario.AssertErrorAsync(
            status,
            code,
            caller ?? _scenario.Organizer,
            HttpMethod.Post,
            Path,
            new { lineups });

    private HashSet<Guid> Ids(params int[] indexes) => [.. indexes.Select(index => _players[index].Id)];
}
