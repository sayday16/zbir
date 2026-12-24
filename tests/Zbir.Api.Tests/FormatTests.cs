using System.Net;
using Zbir.Domain.Recording;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class FormatTests(ApiFixture api) : IAsyncLifetime
{
    private static readonly MatchFormatState Usual = new(7, 2, 5);
    private static readonly MatchFormatState Long = new(60, null, 6);

    private readonly GameEvening _evening = new(api);

    private string GroupPath => $"/api/groups/{_evening.Scenario.Group.Id}/format";

    private string GamePath => $"{_evening.Path}/format";

    public Task InitializeAsync() => _evening.StartAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Group_NewFormat_ChangesOnlyGamesWithoutMatchesAndOwnFormat()
    {
        var gameWithOwnFormat = (await _evening.Scenario.AddGameAsync()).Id;
        var untouchedGame = (await _evening.Scenario.AddGameAsync()).Id;
        await SetGameFormatAsync($"/api/games/{gameWithOwnFormat}/format", new MatchFormatState(10, 3, 4));
        await StartMatchAsync();

        var group = await SetGroupFormatAsync(Long, 2);

        Assert.Equal((Long, 2), (group.Format, group.TeamCount));
        Assert.Equal((Usual, 3), await GetFormatAsync(_evening.GameId));
        Assert.Equal((new MatchFormatState(10, 3, 4), 2), await GetFormatAsync(gameWithOwnFormat));
        Assert.Equal((Long, 2), await GetFormatAsync(untouchedGame));
    }

    [Fact]
    public async Task Game_NewFormat_IsUsedByMatchAndThenLocked()
    {
        await SetGameFormatAsync(GamePath, new MatchFormatState(10, 1, 2));
        var (sessionId, matchId) = await StartMatchAsync();

        var response = await _evening.Scenario.SendAsync<ActionsBody>(
            _evening.Player(3),
            HttpMethod.Post,
            $"{_evening.Path}/recording/{sessionId}/actions",
            new
            {
                actions = new RecorderAction[]
                {
                    new ScoreGoalAction(Guid.NewGuid(), matchId, _evening.Player(1).Id, 540_000)
                }
            });

        var match = Assert.Single(response.State.Matches);
        Assert.Equal((true, 540_000), (match.IsFinished, match.DurationMs));
        Assert.Equal((new MatchFormatState(10, 1, 2), true), (match.Format, match.MustHaveWinner));
        await AssertErrorAsync(HttpStatusCode.Conflict, GameErrors.FormatLocked, GamePath, Usual);
    }

    [Fact]
    public async Task Format_OutOfRange_IsRejected()
    {
        await AssertErrorAsync(HttpStatusCode.BadRequest, GameErrors.FormatInvalid, GamePath, Usual with { Minutes = 0 });
        await AssertErrorAsync(
            HttpStatusCode.BadRequest,
            GameErrors.FormatInvalid,
            GroupPath,
            new { format = Usual with { GoalLimit = 21 }, teamCount = 3 });
        await AssertErrorAsync(
            HttpStatusCode.BadRequest,
            GameErrors.TeamCount,
            GroupPath,
            new { format = Usual, teamCount = 5 });
    }

    [Fact]
    public async Task Format_NotOrganizer_IsRejected()
    {
        var stranger = new ApiScenario(api);
        await stranger.StartAsync();
        var groupBody = new { format = Long, teamCount = 2 };

        await _evening.Scenario.AssertErrorAsync(
            HttpStatusCode.Forbidden,
            GameErrors.OrganizerOnly,
            _evening.Player(1),
            HttpMethod.Put,
            GamePath,
            Long);
        await _evening.Scenario.AssertErrorAsync(
            HttpStatusCode.Forbidden,
            GameErrors.OrganizerOnly,
            _evening.Player(1),
            HttpMethod.Put,
            GroupPath,
            groupBody);
        await stranger.AssertErrorAsync(
            HttpStatusCode.NotFound,
            GameErrors.NotFound,
            stranger.Organizer,
            HttpMethod.Put,
            GroupPath,
            groupBody);
    }

    private async Task<(Guid SessionId, Guid MatchId)> StartMatchAsync()
    {
        var recorder = _evening.Player(3);
        var state = await _evening.Scenario.SendAsync(
            recorder,
            HttpMethod.Post,
            $"{_evening.Path}/recording",
            new { takesOver = false });
        var sessionId = state.Recording!.MySessionId!.Value;
        var matchId = Guid.NewGuid();
        var response = await _evening.Scenario.SendAsync<ActionsBody>(
            recorder,
            HttpMethod.Post,
            $"{_evening.Path}/recording/{sessionId}/actions",
            new
            {
                actions = new RecorderAction[]
                {
                    new StartMatchAction(
                        Guid.NewGuid(),
                        matchId,
                        _evening.TeamId(1),
                        _evening.TeamId(2),
                        ApiFixture.Now)
                }
            });
        Assert.Equal(ActionOutcome.Applied, Assert.Single(response.Results).Outcome);

        return (sessionId, matchId);
    }

    private Task<GroupSummary> SetGroupFormatAsync(MatchFormatState format, int teamCount) =>
        _evening.Scenario.SendAsync<GroupSummary>(
            _evening.Scenario.Organizer,
            HttpMethod.Put,
            GroupPath,
            new { format, teamCount });

    private Task<GameState> SetGameFormatAsync(string path, MatchFormatState format) =>
        _evening.Scenario.SendAsync(_evening.Scenario.Organizer, HttpMethod.Put, path, format);

    private async Task<(MatchFormatState Format, int TeamCount)> GetFormatAsync(Guid gameId)
    {
        var state = await _evening.Scenario.SendAsync(
            _evening.Scenario.Organizer,
            HttpMethod.Get,
            $"/api/games/{gameId}");

        return (state.Format, state.TeamCount);
    }

    private Task AssertErrorAsync(HttpStatusCode status, string code, string path, object body) =>
        _evening.Scenario.AssertErrorAsync(
            status,
            code,
            _evening.Scenario.Organizer,
            HttpMethod.Put,
            path,
            body);

    private sealed record ActionsBody(IReadOnlyList<ActionResult> Results, GameState State);
}
