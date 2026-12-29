using System.Globalization;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Voting;

namespace Zbir.Domain.Tests.Voting;

public class PlayerVotingTests
{
    private static readonly DateTimeOffset OpenTime = Kyiv("2027-01-04T22:00");

    private readonly Game _game;
    private readonly Member[] _players;

    public PlayerVotingTests()
    {
        _game = Game.Create(Guid.NewGuid(), Kyiv("2027-01-04T20:00"), Kyiv("2027-01-03T15:00"));
        _players = [.. Enumerable.Range(1, 6).Select(NewMember)];

        foreach (var player in _players)
        {
            _game.ConfirmAttendance(player, OpenTime);
        }
    }

    [Theory]
    [InlineData("2027-01-04T21:59", VotingPhase.Waiting)]
    [InlineData("2027-01-04T22:00", VotingPhase.Open)]
    [InlineData("2027-01-05T19:59", VotingPhase.Open)]
    [InlineData("2027-01-05T20:00", VotingPhase.Finished)]
    public void GetPhase_AttendanceConfirmed_FollowsKyivTime(string now, VotingPhase phase) =>
        Assert.Equal(phase, PlayerVoting.GetPhase(_game, Kyiv(now)));

    [Theory]
    [InlineData("2027-03-27T20:00", "2027-03-28T20:00")]
    [InlineData("2027-10-30T20:00", "2027-10-31T20:00")]
    public void GetEnd_ClockChange_StaysAtSameLocalTime(string startsAt, string end) =>
        Assert.Equal(Kyiv(end), PlayerVoting.GetEnd(Kyiv(startsAt)));

    [Fact]
    public void GetPhase_LessThanThreePresent_Waits()
    {
        foreach (var player in _players[2..])
        {
            _game.RevokeAttendance(player.Id);
        }

        Assert.Equal(VotingPhase.Waiting, PlayerVoting.GetPhase(_game, OpenTime));
        _game.ConfirmAttendance(_players[2], OpenTime);
        Assert.Equal(VotingPhase.Open, PlayerVoting.GetPhase(_game, OpenTime));
    }

    [Fact]
    public void Create_ForbiddenVote_IsRejected()
    {
        var absent = NewMember(7);

        AssertRefused(VoteRefusal.SelfVote, _players[0], _players[0], OpenTime);
        AssertRefused(VoteRefusal.VoterAbsent, absent, _players[0], OpenTime);
        AssertRefused(VoteRefusal.CandidateAbsent, _players[0], absent, OpenTime);
        AssertRefused(VoteRefusal.Closed, _players[0], _players[1], OpenTime.AddTicks(-1));
        AssertRefused(VoteRefusal.Closed, _players[0], _players[1], Kyiv("2027-01-05T20:00"));
    }

    [Fact]
    public void Change_ForbiddenVote_KeepsPreviousChoice()
    {
        var vote = Vote(0, 1);

        Assert.Throws<InvalidOperationException>(() => vote.Change(_game, _players[0].Id, OpenTime));
        Assert.Throws<InvalidOperationException>(
            () => vote.Change(_game, _players[2].Id, Kyiv("2027-01-05T20:00")));
        Assert.Equal(_players[1].Id, vote.CandidateId);

        vote.Change(_game, _players[2].Id, OpenTime);
        Assert.Equal(_players[2].Id, vote.CandidateId);
    }

    [Fact]
    public void CountVotes_MostVotes_Wins()
    {
        var result = PlayerVoting.CountVotes(_game, [Vote(0, 1), Vote(1, 2), Vote(2, 1), Vote(3, 1)]);

        Assert.Equal([_players[1].Id], result.WinnerIds);
        Assert.Equal((4, 3), (result.VoterCount, result.WinnerVotes));
    }

    [Fact]
    public void CountVotes_Draw_SharesTitle()
    {
        var result = PlayerVoting.CountVotes(_game, [Vote(0, 1), Vote(2, 1), Vote(1, 0), Vote(3, 0), Vote(4, 5)]);

        Assert.Equal(new[] { _players[0].Id, _players[1].Id }.ToHashSet(), result.WinnerIds.ToHashSet());
        Assert.Equal(2, result.WinnerVotes);
    }

    [Fact]
    public void CountVotes_LessThanThreeVoters_HasNoWinner()
    {
        Assert.Empty(PlayerVoting.CountVotes(_game, [Vote(0, 1), Vote(2, 1)]).WinnerIds);
        Assert.Single(PlayerVoting.CountVotes(_game, [Vote(0, 1), Vote(2, 1), Vote(3, 1)]).WinnerIds);
    }

    [Fact]
    public void CountVotes_AttendanceRevoked_IgnoresVotesByAndForPlayer()
    {
        PlayerVote[] votes = [Vote(0, 1), Vote(2, 1), Vote(1, 3), Vote(3, 4), Vote(4, 3), Vote(5, 3)];

        _game.RevokeAttendance(_players[1].Id);
        var result = PlayerVoting.CountVotes(_game, votes);

        Assert.Equal([_players[3].Id], result.WinnerIds);
        Assert.Equal((3, 2), (result.VoterCount, result.WinnerVotes));
    }

    private void AssertRefused(VoteRefusal refusal, Member voter, Member candidate, DateTimeOffset now)
    {
        Assert.Equal(refusal, PlayerVoting.FindRefusal(_game, voter.Id, candidate.Id, now));
        Assert.Throws<InvalidOperationException>(() => PlayerVote.Create(_game, voter.Id, candidate.Id, now));
    }

    private PlayerVote Vote(int voter, int candidate) =>
        PlayerVote.Create(_game, _players[voter].Id, _players[candidate].Id, OpenTime);

    private Member NewMember(int number) => Member.Create(_game.GroupId, $"Player {number}", OpenTime);

    private static DateTimeOffset Kyiv(string localTime) =>
        KyivTime.FromLocal(DateTime.Parse(localTime, CultureInfo.InvariantCulture));
}
