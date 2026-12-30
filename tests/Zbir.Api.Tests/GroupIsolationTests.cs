using System.Net;
using Microsoft.EntityFrameworkCore;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public class GroupIsolationTests(ApiFixture api)
{
    [Fact]
    public async Task ForeignGame_AnyRequest_LooksLikeMissing()
    {
        var (own, foreign) = await StartTwoGroupsAsync();
        var gameId = (await foreign.AddGameAsync()).Id;
        var players = await foreign.AddPlayersAsync(3);
        Guid[][] lineups = [.. players.Select(player => new[] { player.Id })];

        var report = new MatchReportInput(lineups[0], lineups[1], []);

        foreach (var id in new[] { gameId, Guid.NewGuid() })
        {
            (HttpMethod Method, string Path, object? Body)[] requests =
            [
                (HttpMethod.Get, string.Empty, null),
                (HttpMethod.Put, "/teams", new { lineups }),
                (HttpMethod.Post, "/teams/proposal", new { lineups }),
                (HttpMethod.Post, "/attendance", new { memberIds = lineups[0] }),
                (HttpMethod.Delete, $"/attendance/{players[0].Id}", null),
                (HttpMethod.Put, "/player-vote", new { candidateId = players[0].Id }),
                (HttpMethod.Post, "/matches", new PlayedMatchInput(Guid.NewGuid(), id, id, report)),
                (HttpMethod.Put, $"/matches/{Guid.NewGuid()}", report),
                (HttpMethod.Post, "/recording", new { takesOver = true }),
                (HttpMethod.Post, $"/recording/{Guid.NewGuid()}/actions", new { actions = Array.Empty<object>() }),
                (HttpMethod.Get, "/late-actions", null),
                (HttpMethod.Post, $"/late-actions/{Guid.NewGuid()}/review", null)
            ];

            foreach (var (method, path, body) in requests)
            {
                await own.AssertErrorAsync(
                    HttpStatusCode.NotFound,
                    GameErrors.NotFound,
                    own.Organizer,
                    method,
                    $"/api/games/{id}{path}",
                    body);
            }
        }

        Assert.False(await own.QueryAsync(
            dbContext => dbContext.LedgerEntries.AnyAsync(entry => entry.GroupId == foreign.Group.Id)));
    }

    [Fact]
    public async Task ForeignGroup_Games_LookLikeMissing()
    {
        var (own, foreign) = await StartTwoGroupsAsync();

        await own.AssertErrorAsync(
            HttpStatusCode.NotFound,
            GameErrors.NotFound,
            own.Organizer,
            HttpMethod.Get,
            $"/api/groups/{foreign.Group.Id}/games");
    }

    [Fact]
    public async Task OwnGame_ForeignMembers_AreRejected()
    {
        var (own, foreign) = await StartTwoGroupsAsync();
        var path = $"/api/games/{(await own.AddGameAsync()).Id}";
        var strangers = await foreign.AddPlayersAsync(3);

        await own.AssertErrorAsync(
            HttpStatusCode.BadRequest,
            GameErrors.MemberNotFound,
            own.Organizer,
            HttpMethod.Put,
            $"{path}/teams",
            new { lineups = strangers.Select(stranger => new[] { stranger.Id }) });
        await own.AssertErrorAsync(
            HttpStatusCode.BadRequest,
            GameErrors.MemberNotFound,
            own.Organizer,
            HttpMethod.Post,
            $"{path}/attendance",
            new { memberIds = new[] { strangers[0].Id } });
    }

    private async Task<(ApiScenario Own, ApiScenario Foreign)> StartTwoGroupsAsync()
    {
        var own = new ApiScenario(api);
        var foreign = new ApiScenario(api);
        await own.StartAsync();
        await foreign.StartAsync();

        return (own, foreign);
    }
}
