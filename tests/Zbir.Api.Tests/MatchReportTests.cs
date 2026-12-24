using System.Net;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class MatchReportTests(ApiFixture api) : IAsyncLifetime
{
    private readonly GameEvening _evening = new(api);

    public Task InitializeAsync() => _evening.StartAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Record_SentTwice_CreatesOneMatch()
    {
        var input = CreateMatch(new MatchReportInput(
            _evening.Lineup(1),
            _evening.Lineup(2),
            [new GoalInput(_evening.Player(1).Id)]));

        await RecordAsync(input);
        var state = await RecordAsync(input);

        var match = Assert.Single(state.Matches);
        Assert.Equal((1, 0, null), (match.FirstScore, match.SecondScore, match.DurationMs));
        Assert.Equal(new TeamPair(_evening.TeamId(1), _evening.TeamId(3)), state.NextPair);
    }

    [Fact]
    public async Task Correct_WrongScorer_ChangesWinner()
    {
        var input = CreateMatch(new MatchReportInput(
            _evening.Lineup(1),
            _evening.Lineup(2),
            [new GoalInput(_evening.Player(1).Id)]));
        await RecordAsync(input);

        var state = await _evening.Scenario.SendAsync(
            _evening.Scenario.Organizer,
            HttpMethod.Put,
            $"{_evening.Path}/matches/{input.Id}",
            input.Report with { Goals = [new GoalInput(_evening.Player(2).Id, 1000)], DurationMs = 60_000 });

        var match = Assert.Single(state.Matches);
        Assert.Equal(_evening.TeamId(2), match.WinnerTeamId);
        Assert.Equal([new GoalState(_evening.Player(2).Id, 1000)], match.Goals);
        Assert.Equal(60_000, match.DurationMs);
    }

    [Fact]
    public async Task Record_InvalidReports_AreRejected()
    {
        var report = new MatchReportInput(_evening.Lineup(1), _evening.Lineup(2), []);

        await AssertRejectedAsync(GameErrors.RuleViolation, CreateMatch(report));
        await AssertRejectedAsync(
            GameErrors.RuleViolation,
            CreateMatch(report with { SecondLineup = _evening.Lineup(1) }));
        await AssertRejectedAsync(
            GameErrors.MemberNotFound,
            CreateMatch(report with { FirstLineup = [Guid.NewGuid()] }));
        await AssertRejectedAsync(
            GameErrors.TimeOutOfRange,
            CreateMatch(report with { DurationMs = long.MaxValue }));
        await AssertRejectedAsync(
            GameErrors.TeamNotFound,
            CreateMatch(report) with { FirstTeamId = Guid.NewGuid() });
    }

    [Fact]
    public async Task Record_IdOfForeignMatch_ChangesNothing()
    {
        var foreign = new GameEvening(api);
        await foreign.StartAsync();
        var foreignMatch = new PlayedMatchInput(
            Guid.NewGuid(),
            foreign.TeamId(1),
            foreign.TeamId(2),
            new MatchReportInput(foreign.Lineup(1), foreign.Lineup(2), [new GoalInput(foreign.Player(1).Id)]));
        await foreign.Scenario.SendAsync(
            foreign.Scenario.Organizer,
            HttpMethod.Post,
            $"{foreign.Path}/matches",
            foreignMatch);
        var report = new MatchReportInput(
            _evening.Lineup(1),
            _evening.Lineup(2),
            [new GoalInput(_evening.Player(1).Id)]);

        await _evening.Scenario.AssertErrorAsync(
            HttpStatusCode.Conflict,
            GameErrors.MatchIdTaken,
            _evening.Scenario.Organizer,
            HttpMethod.Post,
            $"{_evening.Path}/matches",
            CreateMatch(report) with { Id = foreignMatch.Id });
        await _evening.Scenario.AssertErrorAsync(
            HttpStatusCode.NotFound,
            GameErrors.MatchNotFound,
            _evening.Scenario.Organizer,
            HttpMethod.Put,
            $"{_evening.Path}/matches/{foreignMatch.Id}",
            report);
    }

    [Fact]
    public async Task Record_NotOrganizer_IsForbidden()
    {
        var report = new MatchReportInput(_evening.Lineup(1), _evening.Lineup(2), []);

        await _evening.Scenario.AssertErrorAsync(
            HttpStatusCode.Forbidden,
            GameErrors.OrganizerOnly,
            _evening.Player(3),
            HttpMethod.Post,
            $"{_evening.Path}/matches",
            CreateMatch(report));
        await _evening.Scenario.AssertErrorAsync(
            HttpStatusCode.Forbidden,
            GameErrors.OrganizerOnly,
            _evening.Player(3),
            HttpMethod.Put,
            $"{_evening.Path}/matches/{Guid.NewGuid()}",
            report);
    }

    private PlayedMatchInput CreateMatch(MatchReportInput report) =>
        new(Guid.NewGuid(), _evening.TeamId(1), _evening.TeamId(2), report);

    private Task<GameState> RecordAsync(PlayedMatchInput input) => _evening.Scenario.SendAsync(
        _evening.Scenario.Organizer,
        HttpMethod.Post,
        $"{_evening.Path}/matches",
        input);

    private Task AssertRejectedAsync(string code, PlayedMatchInput input) => _evening.Scenario.AssertErrorAsync(
        HttpStatusCode.BadRequest,
        code,
        _evening.Scenario.Organizer,
        HttpMethod.Post,
        $"{_evening.Path}/matches",
        input);
}
