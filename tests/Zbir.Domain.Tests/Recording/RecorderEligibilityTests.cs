using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Recording;
using Zbir.Domain.Tests.Games;

namespace Zbir.Domain.Tests.Recording;

public class RecorderEligibilityTests
{
    private const long OrganizerId = 1000;

    private readonly Group _group = Group.Create("Thursday Futsal", Evening.StartsAt);
    private readonly Game _game;
    private readonly Member[] _players;
    private readonly List<Match> _matches = [];

    public RecorderEligibilityTests()
    {
        _group.IssueConnectionCode("code", Evening.StartsAt);
        _group.TryConnectChat("code", -1, OrganizerId, Evening.StartsAt);
        _game = Game.Create(_group.Id, Evening.StartsAt, Evening.StartsAt);
        _players = [.. Enumerable.Range(1, 3).Select(number => CreateMember(OrganizerId + number))];
        _game.SetTeams([.. _players.Select(player => new[] { player })]);
    }

    [Fact]
    public void CanRecord_BeforeFirstMatch_OnlyThirdTeam()
    {
        Assert.Equal([false, false, true], _players.Select(CanRecord));
    }

    [Fact]
    public void CanRecord_DuringMatch_OnlySittingTeam()
    {
        StartMatch(first: 1, second: 3);

        Assert.Equal([false, true, false], _players.Select(CanRecord));
    }

    [Fact]
    public void CanRecord_AfterMatch_OnlyTeamThatLeavesField()
    {
        var match = StartMatch(first: 1, second: 2);
        match.ScoreGoal(_players[0].Id, TimeSpan.FromMinutes(1));
        match.ScoreGoal(_players[0].Id, TimeSpan.FromMinutes(2));

        Assert.Equal([false, true, false], _players.Select(CanRecord));
    }

    [Fact]
    public void CanRecord_MovedToSittingTeamDuringMatch_IsStillPlaying()
    {
        StartMatch(first: 1, second: 2);
        _game.AssignPlayer(_players[0], _game.Teams.Single(team => team.Number == 3));

        Assert.False(CanRecord(_players[0]));
    }

    [Fact]
    public void CanRecord_TwoTeams_AnyPlayer()
    {
        _game.SetTeams([[_players[0]], [_players[1], _players[2]]]);
        Assert.All(_players, player => Assert.True(CanRecord(player)));

        StartMatch(first: 1, second: 2);

        Assert.All(_players, player => Assert.True(CanRecord(player)));
        Assert.False(CanRecord(CreateMember(2000)));
    }

    [Fact]
    public void CanRecord_Organizer_Always()
    {
        var organizer = CreateMember(OrganizerId);
        StartMatch(first: 1, second: 2);

        Assert.True(CanRecord(organizer));
    }

    [Fact]
    public void CanRecord_WithoutTeamOrTelegramOrGroup_IsRejected()
    {
        var withoutTelegram = Member.Create(_group.Id, "No Telegram", Evening.StartsAt);
        _game.AssignPlayer(withoutTelegram, _game.Teams.Single(team => team.Number == 3));
        var stranger = Member.Create(Guid.NewGuid(), "Stranger", Evening.StartsAt);
        stranger.LinkTelegram(OrganizerId);

        Assert.False(CanRecord(CreateMember(2000)));
        Assert.False(CanRecord(withoutTelegram));
        Assert.False(CanRecord(stranger));
    }

    private bool CanRecord(Member member) => RecorderEligibility.CanRecord(member, _group, _game, _matches);

    private Match StartMatch(int first, int second)
    {
        var match = Match.Start(
            _game,
            _matches.Count + 1,
            _game.Teams.Single(team => team.Number == first),
            _game.Teams.Single(team => team.Number == second),
            Evening.StartsAt);
        _matches.Add(match);

        return match;
    }

    private Member CreateMember(long telegramUserId)
    {
        var member = Member.Create(_group.Id, $"Player {telegramUserId}", Evening.StartsAt);
        member.LinkTelegram(telegramUserId);

        return member;
    }
}
