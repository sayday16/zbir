using System.Net;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Infrastructure.Games;
using Zbir.Infrastructure.Statistics;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class StatisticsTests(ApiFixture api) : IAsyncLifetime
{
    private readonly ApiScenario _scenario = new(api);

    private Member[] _players = [];

    private string Path => $"/api/groups/{_scenario.Group.Id}/statistics";

    public async Task InitializeAsync()
    {
        await _scenario.StartAsync();
        _players = await _scenario.AddPlayersAsync(4);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task AllTime_PlayedMatches_ShowsPlayersAndLeaders()
    {
        await PlayAsync(LocalTime(2026, 1, 12), [[0, 0], [0], [2]]);

        var statistics = await GetAsync(_players[1]);

        Assert.Equal((_players[1].Id, null), (statistics.MemberId, statistics.Month));
        Assert.Equal(["2026-01"], statistics.Months);
        Assert.Equal(5, statistics.Players.Count);
        Assert.Equal(
            new PlayerRow(_players[0].Id, "Player 1", 1, 3, 2, 3, 180_000, 0, 3),
            RowOf(statistics, 0));
        Assert.Equal(
            new PlayerRow(_players[3].Id, "Player 4", 0, 3, 1, 0, 180_000, 0, 3),
            RowOf(statistics, 3));
        Assert.Equal([Leader(1, 0, 3), Leader(2, 2, 1)], statistics.Scorers);
        Assert.Equal(
            [Leader(1, 0, 2), Leader(1, 1, 2), Leader(3, 2, 1), Leader(3, 3, 1)],
            statistics.Winners);
        Assert.Equal([1, 1, 1, 1], statistics.Streaks.Select(leader => leader.Place));
        Assert.Equal(10, statistics.MinPairMatches);
        Assert.Empty(statistics.Pairs);
    }

    [Fact]
    public async Task Month_GamesAroundMidnight_FollowsKyivTime()
    {
        await PlayAsync(LocalTime(2026, 1, 31, 23, 30), [[0]]);
        await PlayAsync(LocalTime(2026, 2, 1, 0, 30), [[2, 2]]);

        var january = await GetAsync(_players[0], "2026-01");
        var february = await GetAsync(_players[0], "2026-02");
        var march = await GetAsync(_players[0], "2026-03");
        var allTime = await GetAsync(_players[0]);

        Assert.Equal([Leader(1, 0, 1)], january.Scorers);
        Assert.Equal([Leader(1, 2, 2)], february.Scorers);
        Assert.Empty(march.Scorers);
        Assert.Equal((1, 1), (RowOf(january, 0).Matches, RowOf(january, 0).GamesAttended));
        Assert.Equal((2, 2), (RowOf(allTime, 0).Matches, RowOf(allTime, 0).GamesAttended));
        Assert.All([january, february, march, allTime], shown => Assert.Equal(["2026-02", "2026-01"], shown.Months));
    }

    [Fact]
    public async Task Pairs_EnoughMatches_AreRankedByShareOfWins()
    {
        await PlayAsync(LocalTime(2026, 1, 12), [[0], [0], [0], [2]]);

        Assert.Empty((await GetAsync(_players[0], "2026-01")).Pairs);

        await PlayAsync(LocalTime(2026, 1, 19), [[0]]);
        var month = await GetAsync(_players[0], "2026-01");

        Assert.Equal(5, month.MinPairMatches);
        Assert.Equal(
            [(1, 5, 4), (2, 5, 1)],
            month.Pairs.Select(pair => (pair.Place, pair.Matches, pair.Wins)));
        Assert.Equal(
            new[] { _players[0].Id, _players[1].Id }.Order(),
            new[] { month.Pairs[0].FirstMemberId, month.Pairs[0].SecondMemberId }.Order());
        Assert.Empty((await GetAsync(_players[0])).Pairs);
    }

    [Fact]
    public async Task CorrectedMatch_ChangesLeaders()
    {
        var game = await PlayAsync(LocalTime(2026, 1, 12), [[0]]);
        var match = Assert.Single((await _scenario.SendAsync(
            _scenario.Organizer,
            HttpMethod.Get,
            $"/api/games/{game.Id}")).Matches);

        await _scenario.SendAsync(
            _scenario.Organizer,
            HttpMethod.Put,
            $"/api/games/{game.Id}/matches/{match.Id}",
            new MatchReportInput(match.FirstLineup, match.SecondLineup, [new GoalInput(_players[2].Id)]));

        var statistics = await GetAsync(_players[0]);
        Assert.Equal([Leader(1, 2, 1)], statistics.Scorers);
        Assert.Equal([Leader(1, 2, 1), Leader(1, 3, 1)], statistics.Winners);
        Assert.Equal((0, 1), (RowOf(statistics, 0).KnownPlayTimeMs, RowOf(statistics, 0).MatchesWithUnknownTime));
    }

    [Fact]
    public async Task FutureGame_WithoutMatches_IsNotShownAsMonth()
    {
        await _scenario.AddGameAsync(LocalTime(2026, 5, 4));

        Assert.Empty((await GetAsync(_players[0])).Months);
    }

    [Fact]
    public async Task OtherGroup_SeesNothing()
    {
        var other = new ApiScenario(api);
        await other.StartAsync();
        await PlayAsync(LocalTime(2026, 1, 12), [[0]]);

        foreach (var groupId in new[] { _scenario.Group.Id, Guid.NewGuid() })
        {
            await other.AssertErrorAsync(
                HttpStatusCode.NotFound,
                GameErrors.NotFound,
                other.Organizer,
                HttpMethod.Get,
                $"/api/groups/{groupId}/statistics");
        }

        var own = await other.SendAsync<GroupStatistics>(
            other.Organizer,
            HttpMethod.Get,
            $"/api/groups/{other.Group.Id}/statistics");
        Assert.Equal([other.Organizer.Id], own.Players.Select(player => player.MemberId));
        Assert.Empty(own.Scorers);
        Assert.Empty(own.Months);
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("2026-1")]
    [InlineData("0001-01")]
    [InlineData("9999-12")]
    [InlineData("january")]
    [InlineData("")]
    public async Task InvalidMonth_IsRejected(string month)
    {
        await _scenario.AssertErrorAsync(
            HttpStatusCode.BadRequest,
            GameErrors.MonthInvalid,
            _players[0],
            HttpMethod.Get,
            $"{Path}?month={month}");
    }

    private static DateTimeOffset LocalTime(int year, int month, int day, int hour = 20, int minute = 0) =>
        new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.FromHours(month is > 3 and < 11 ? 3 : 2))
            .ToUniversalTime();

    private async Task<Game> PlayAsync(DateTimeOffset startsAt, int[][] scorersOfMatches)
    {
        var game = Game.Create(_scenario.Group.Id, startsAt, startsAt);
        Member[] first = [_players[0], _players[1]];
        Member[] second = [_players[2], _players[3]];
        game.SetTeams([first, second]);
        game.ConfirmAttendance(_players[0], startsAt);
        var matches = scorersOfMatches.Select((scorers, index) => Match.RecordPlayed(
            game,
            index + 1,
            game.Teams.Single(team => team.Number == 1),
            game.Teams.Single(team => team.Number == 2),
            new MatchReport(
                first,
                second,
                [.. scorers.Select(scorer => new ReportedGoal(_players[scorer].Id))],
                TimeSpan.FromMinutes(1))));
        await _scenario.SaveAsync([game, .. matches]);

        return game;
    }

    private Task<GroupStatistics> GetAsync(Member member, string? month = null) =>
        _scenario.SendAsync<GroupStatistics>(
            member,
            HttpMethod.Get,
            month is null ? Path : $"{Path}?month={month}");

    private PlayerRow RowOf(GroupStatistics statistics, int player) =>
        statistics.Players.Single(row => row.MemberId == _players[player].Id);

    private LeaderRow Leader(int place, int player, int value) => new(place, _players[player].Id, value);
}
