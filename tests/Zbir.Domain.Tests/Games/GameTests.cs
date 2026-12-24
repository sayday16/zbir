using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Domain.Tests.Games;

public class GameTests
{
    private static readonly DateTimeOffset StartsAt = Evening.StartsAt;

    [Fact]
    public void Create_EmptyGroupId_Throws()
    {
        Assert.Throws<ArgumentException>(() => Game.Create(Guid.Empty, StartsAt, StartsAt));
    }

    [Fact]
    public void ConfirmAttendance_Twice_KeepsOneRecord()
    {
        var evening = new Evening();
        var member = evening.Player(1);

        evening.Game.ConfirmAttendance(member, StartsAt);
        evening.Game.ConfirmAttendance(member, StartsAt.AddHours(1));

        var attendance = Assert.Single(evening.Game.Attendances);
        Assert.Equal(StartsAt, attendance.ConfirmedAt);
    }

    [Fact]
    public void RevokeAttendance_ConfirmedByMistake_RemovesRecord()
    {
        var evening = new Evening();
        evening.Game.ConfirmAttendance(evening.Player(1), StartsAt);

        evening.Game.RevokeAttendance(evening.Player(1).Id);

        Assert.Empty(evening.Game.Attendances);
    }

    [Fact]
    public void ConfirmAttendance_MemberOfAnotherGroup_Throws()
    {
        var stranger = Member.Create(Guid.NewGuid(), "Stranger", StartsAt);

        Assert.Throws<ArgumentException>(() => new Evening().Game.ConfirmAttendance(stranger, StartsAt));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void FormTeams_UnsupportedCount_Throws(int count)
    {
        var game = Game.Create(Guid.NewGuid(), StartsAt, StartsAt);

        Assert.Throws<ArgumentOutOfRangeException>(() => game.FormTeams(count));
    }

    [Fact]
    public void FormTeams_Twice_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => new Evening().Game.FormTeams(3));
    }

    [Fact]
    public void SetTeams_FewerTeams_MovesListedPlayersAndRemovesOthers()
    {
        var evening = new Evening(teamCount: 4, playersPerTeam: 1);
        var firstTeam = evening.Team(1);
        Member[] players = [evening.Player(4), evening.Player(1), evening.Player(2)];

        evening.Game.SetTeams([[players[0]], [players[1]], [players[2]]]);

        Assert.Equal(3, evening.Game.Teams.Count);
        Assert.Same(firstTeam, evening.Team(1));
        Assert.Equal(
            [
                (players[0].Id, firstTeam.Id),
                (players[1].Id, evening.Team(2).Id),
                (players[2].Id, evening.Team(3).Id)
            ],
            evening.Game.Players
                .Select(player => (player.MemberId, player.TeamId))
                .OrderBy(player => evening.Game.Teams.Single(team => team.Id == player.TeamId).Number));
    }

    [Fact]
    public void AssignPlayer_AlreadyInAnotherTeam_MovesPlayer()
    {
        var evening = new Evening();
        var member = evening.Player(1);

        evening.Game.AssignPlayer(member, evening.Team(2));

        var player = Assert.Single(evening.Game.Players, player => player.MemberId == member.Id);
        Assert.Equal(evening.Team(2).Id, player.TeamId);
    }

    [Fact]
    public void AssignPlayer_MemberOfAnotherGroup_Throws()
    {
        var evening = new Evening();
        var stranger = Member.Create(Guid.NewGuid(), "Stranger", StartsAt);

        Assert.Throws<ArgumentException>(() => evening.Game.AssignPlayer(stranger, evening.Team(1)));
    }

    [Fact]
    public void AssignPlayer_TeamOfAnotherGame_Throws()
    {
        var evening = new Evening();

        Assert.Throws<ArgumentException>(
            () => evening.Game.AssignPlayer(evening.Player(1), new Evening().Team(1)));
    }
}
