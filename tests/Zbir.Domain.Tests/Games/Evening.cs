using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Domain.Tests.Games;

internal sealed class Evening
{
    public static readonly DateTimeOffset StartsAt = new(2026, 1, 15, 18, 0, 0, TimeSpan.Zero);

    private readonly Dictionary<Guid, List<Member>> _lineups = [];

    public Evening(int teamCount = 4, int playersPerTeam = 5, MatchFormat? format = null)
    {
        Game = Game.Create(Guid.NewGuid(), StartsAt, StartsAt, format);
        Game.FormTeams(teamCount);

        foreach (var team in Game.Teams)
        {
            _lineups[team.Id] = [];

            for (var index = 1; index <= playersPerTeam; index++)
            {
                var member = NewMember($"Player {team.Number}-{index}");
                _lineups[team.Id].Add(member);
                Game.AssignPlayer(member, team);
            }
        }
    }

    public Game Game { get; }

    public Team Team(int number) => Game.Teams.Single(team => team.Number == number);

    public IReadOnlyList<Member> Lineup(int teamNumber) => _lineups[Team(teamNumber).Id];

    public Member Player(int teamNumber, int index = 1) => Lineup(teamNumber)[index - 1];

    public Member NewMember(string name) => Member.Create(Game.GroupId, name, StartsAt);
}
