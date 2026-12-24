using Zbir.Domain.Groups;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.Tests;

internal sealed class GameEvening(ApiFixture api)
{
    private const int TeamCount = 3;
    private const int PlayersPerTeam = 2;

    private Member[] _players = [];

    public ApiScenario Scenario { get; } = new(api);

    public Guid GameId { get; private set; }

    public string Path => $"/api/games/{GameId}";

    public IReadOnlyList<TeamState> Teams { get; private set; } = [];

    public Member Player(int team, int index = 1) => _players[(team - 1) * PlayersPerTeam + index - 1];

    public Guid TeamId(int number) => Teams[number - 1].Id;

    public Guid[] Lineup(int team) => [Player(team, 1).Id, Player(team, 2).Id];

    public async Task StartAsync()
    {
        await Scenario.StartAsync();
        _players = await Scenario.AddPlayersAsync(TeamCount * PlayersPerTeam);
        GameId = (await Scenario.AddGameAsync()).Id;
        var state = await Scenario.SendAsync(
            Scenario.Organizer,
            HttpMethod.Put,
            $"{Path}/teams",
            new { lineups = Enumerable.Range(1, TeamCount).Select(Lineup) });
        Teams = state.Teams;
    }

    public Task<GameState> GetStateAsync(Member member) => Scenario.SendAsync(member, HttpMethod.Get, Path);
}
