using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Domain.Tests.Games;

public class MatchFormatTests
{
    [Theory]
    [InlineData(0, 2, 5)]
    [InlineData(121, 2, 5)]
    [InlineData(7, 0, 5)]
    [InlineData(7, 21, 5)]
    [InlineData(7, null, 0)]
    [InlineData(7, null, 12)]
    public void Create_OutOfRange_Throws(int minutes, int? goalLimit, int playersOnField)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MatchFormat(minutes, goalLimit, playersOnField));
    }

    [Fact]
    public void FollowGroupFormat_GameWithOwnFormat_KeepsIt()
    {
        var own = new MatchFormat(60, null, 6);
        var changed = new Evening().Game;
        changed.SetOwnFormat(own);
        var usual = new Evening().Game;

        changed.FollowGroupFormat(new MatchFormat(10, 3, 5));
        usual.FollowGroupFormat(new MatchFormat(10, 3, 5));

        Assert.Equal(own, changed.Format);
        Assert.Equal(new MatchFormat(10, 3, 5), usual.Format);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void SetGameFormat_UnsupportedTeamCount_Throws(int teamCount)
    {
        var group = Group.Create("Thursday Futsal", Evening.StartsAt);

        Assert.Throws<ArgumentOutOfRangeException>(() => group.SetGameFormat(new MatchFormat(10, 3, 5), teamCount));
        Assert.Equal(MatchFormat.Default, group.Format);
    }
}
