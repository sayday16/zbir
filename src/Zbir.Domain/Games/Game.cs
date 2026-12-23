using Zbir.Domain.Groups;

namespace Zbir.Domain.Games;

public sealed class Game
{
    public const int MinTeams = 3;
    public const int MaxTeams = 4;

    private readonly List<Attendance> _attendances = [];
    private readonly List<Team> _teams = [];
    private readonly List<TeamPlayer> _players = [];

    private Game(Guid id, Guid groupId, DateTimeOffset startsAt, DateTimeOffset createdAt)
    {
        Id = id;
        GroupId = groupId;
        StartsAt = startsAt;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public DateTimeOffset StartsAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyCollection<Attendance> Attendances => _attendances;

    public IReadOnlyCollection<Team> Teams => _teams;

    public IReadOnlyCollection<TeamPlayer> Players => _players;

    public static Game Create(Guid groupId, DateTimeOffset startsAt, DateTimeOffset createdAt)
    {
        if (groupId == Guid.Empty)
        {
            throw new ArgumentException("Group id is required.", nameof(groupId));
        }

        return new Game(Guid.CreateVersion7(), groupId, startsAt.ToUniversalTime(), createdAt.ToUniversalTime());
    }

    public void ConfirmAttendance(Member member, DateTimeOffset confirmedAt)
    {
        EnsureSameGroup(member);

        if (_attendances.All(attendance => attendance.MemberId != member.Id))
        {
            _attendances.Add(new Attendance(Id, member.Id, GroupId, confirmedAt.ToUniversalTime()));
        }
    }

    public void RevokeAttendance(Guid memberId) =>
        _attendances.RemoveAll(attendance => attendance.MemberId == memberId);

    public void FormTeams(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, MinTeams);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxTeams);

        if (_teams.Count > 0)
        {
            throw new InvalidOperationException("Teams are already formed.");
        }

        _teams.AddRange(Enumerable.Range(1, count)
            .Select(number => new Team(Guid.CreateVersion7(), GroupId, Id, number)));
    }

    public void AssignPlayer(Member member, Team team)
    {
        EnsureSameGroup(member);
        EnsureOwnTeam(team);

        var player = _players.SingleOrDefault(player => player.MemberId == member.Id);

        if (player is null)
        {
            _players.Add(new TeamPlayer(Id, member.Id, GroupId, team.Id));
        }
        else
        {
            player.MoveTo(team);
        }
    }

    public void RemovePlayer(Guid memberId) =>
        _players.RemoveAll(player => player.MemberId == memberId);

    internal void EnsureSameGroup(Member member)
    {
        if (member.GroupId != GroupId)
        {
            throw new ArgumentException("Member belongs to another group.", nameof(member));
        }
    }

    internal void EnsureOwnTeam(Team team)
    {
        if (team.GameId != Id)
        {
            throw new ArgumentException("Team belongs to another game.", nameof(team));
        }
    }
}
