using System.Net;
using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Voting;
using Zbir.Infrastructure.Games;
using Zbir.Infrastructure.Voting;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class PlayerVoteTests(ApiFixture api) : IAsyncLifetime
{
    private static readonly DateTimeOffset VotingOpenStart = ApiFixture.Now - PlayerVoting.StartDelay;
    private static readonly DateTimeOffset VotingFinishedStart = ApiFixture.Now.AddDays(-1);

    private readonly ApiScenario _scenario = new(api);
    private Member[] _players = [];

    public async Task InitializeAsync()
    {
        await _scenario.StartAsync();
        _players = await _scenario.AddPlayersAsync(5);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Vote_ThenChanged_CountsOnce()
    {
        var game = await AddGameAsync(VotingOpenStart, presentCount: 4);
        await VoteAsync(game, 0, 1);

        var voting = await VoteAsync(game, 0, 2);

        Assert.Equal(_players[2].Id, voting.MyCandidateId);
        Assert.Equal(1, voting.VoterCount);
        Assert.Equal(1, await _scenario.QueryAsync(
            dbContext => dbContext.PlayerVotes.CountAsync(vote => vote.GameId == game.Id)));
    }

    [Fact]
    public async Task Vote_ConcurrentRequests_CountOnce()
    {
        var game = await AddGameAsync(VotingOpenStart, presentCount: 4);

        await Task.WhenAll(Enumerable.Range(0, 6).Select(index => VoteAsync(game, 0, 1 + index % 3)));

        Assert.Equal(1, (await GetVotingAsync(game, _players[0])).VoterCount);
    }

    [Fact]
    public async Task Vote_OpenVoting_ShowsOthersOnlyVoterCount()
    {
        var game = await AddGameAsync(VotingOpenStart, presentCount: 4);
        await VoteAsync(game, 0, 1);
        await VoteAsync(game, 2, 1);
        await VoteAsync(game, 3, 1);

        foreach (var member in new[] { _players[1], _players[4], _scenario.Organizer })
        {
            var voting = await GetVotingAsync(game, member);

            Assert.Equal(VotingPhase.Open, voting.Phase);
            Assert.Equal((3, 0), (voting.VoterCount, voting.WinnerVotes));
            Assert.Empty(voting.WinnerIds);
            Assert.Null(voting.MyCandidateId);
        }
    }

    [Fact]
    public async Task Vote_NotAllowed_IsRejected()
    {
        var game = await AddGameAsync(VotingOpenStart, presentCount: 4);

        await AssertErrorAsync(HttpStatusCode.BadRequest, GameErrors.SelfVote, game, 0, 0);
        await AssertErrorAsync(HttpStatusCode.BadRequest, GameErrors.CandidateAbsent, game, 0, 4);
        await AssertErrorAsync(HttpStatusCode.Forbidden, GameErrors.VoterAbsent, game, 4, 0);
        Assert.Equal(0, (await GetVotingAsync(game, _players[0])).VoterCount);
    }

    [Fact]
    public async Task Vote_OutsideVotingTime_IsRejected()
    {
        var early = await AddGameAsync(VotingOpenStart.AddMinutes(1), presentCount: 4);
        var late = await AddGameAsync(VotingFinishedStart, presentCount: 4);
        var unconfirmed = await AddGameAsync(VotingOpenStart, presentCount: 2);

        foreach (var game in new[] { early, late, unconfirmed })
        {
            await AssertErrorAsync(HttpStatusCode.Conflict, GameErrors.VotingClosed, game, 0, 1);
        }

        Assert.Equal(VotingPhase.Waiting, (await GetVotingAsync(early, _players[0])).Phase);
        Assert.Equal(VotingPhase.Finished, (await GetVotingAsync(late, _players[0])).Phase);
        Assert.Equal(VotingPhase.Waiting, (await GetVotingAsync(unconfirmed, _players[0])).Phase);
    }

    [Fact]
    public async Task Result_FinishedVoting_IsShownToEveryone()
    {
        var game = await AddGameAsync(VotingFinishedStart, presentCount: 4);
        await SaveVotesAsync(game, (0, 1), (1, 2), (2, 1));

        var voting = await GetVotingAsync(game, _players[4]);

        Assert.Equal([_players[1].Id], voting.WinnerIds);
        Assert.Equal((3, 2), (voting.VoterCount, voting.WinnerVotes));
    }

    [Fact]
    public async Task Result_AttendanceRevoked_IgnoresVotesOfPlayer()
    {
        var game = await AddGameAsync(VotingFinishedStart, presentCount: 5);
        await SaveVotesAsync(game, (0, 1), (2, 1), (1, 3), (3, 4), (4, 3));

        await _scenario.SendAsync(
            _scenario.Organizer,
            HttpMethod.Delete,
            $"/api/games/{game.Id}/attendance/{_players[1].Id}");

        var voting = await GetVotingAsync(game, _players[0]);
        Assert.Equal(2, voting.VoterCount);
        Assert.Empty(voting.WinnerIds);
        Assert.Null(voting.MyCandidateId);
    }

    private async Task<Game> AddGameAsync(DateTimeOffset startsAt, int presentCount)
    {
        var game = Game.Create(_scenario.Group.Id, startsAt, startsAt);

        foreach (var player in _players[..presentCount])
        {
            game.ConfirmAttendance(player, ApiFixture.Now);
        }

        await _scenario.SaveAsync(game);

        return game;
    }

    private Task SaveVotesAsync(Game game, params (int Voter, int Candidate)[] votes) => _scenario.SaveAsync(
        votes.Select(vote => PlayerVote.Create(
            game,
            _players[vote.Voter].Id,
            _players[vote.Candidate].Id,
            PlayerVoting.GetStart(game.StartsAt))));

    private async Task<VotingState> VoteAsync(Game game, int voter, int candidate) => (await _scenario.SendAsync(
        _players[voter],
        HttpMethod.Put,
        $"/api/games/{game.Id}/player-vote",
        new { candidateId = _players[candidate].Id })).Voting;

    private async Task<VotingState> GetVotingAsync(Game game, Member member) =>
        (await _scenario.SendAsync(member, HttpMethod.Get, $"/api/games/{game.Id}")).Voting;

    private Task AssertErrorAsync(HttpStatusCode status, string code, Game game, int voter, int candidate) =>
        _scenario.AssertErrorAsync(
            status,
            code,
            _players[voter],
            HttpMethod.Put,
            $"/api/games/{game.Id}/player-vote",
            new { candidateId = _players[candidate].Id });
}
