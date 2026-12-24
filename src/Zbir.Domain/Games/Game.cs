using Zbir.Domain.Groups;

namespace Zbir.Domain.Games;

public sealed class Game
{
    public const int MinTeams = 2;
    public const int MaxTeams = 4;
    public const int MaxSizeGapAfterMove = 2;

    private readonly List<Attendance> _attendances = [];
    private readonly List<Team> _teams = [];
    private readonly List<TeamPlayer> _players = [];

    private Game(Guid id, Guid groupId, DateTimeOffset startsAt, DateTimeOffset createdAt)
    {
        Id = id;
        GroupId = groupId;
        StartsAt = startsAt;
        CreatedAt = createdAt;
        Format = MatchFormat.Default;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public DateTimeOffset StartsAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public MatchFormat Format { get; private set; }

    public bool HasOwnFormat { get; private set; }

    public IReadOnlyCollection<Attendance> Attendances => _attendances;

    public IReadOnlyCollection<Team> Teams => _teams;

    public IReadOnlyCollection<TeamPlayer> Players => _players;

    public static Game Create(
        Guid groupId,
        DateTimeOffset startsAt,
        DateTimeOffset createdAt,
        MatchFormat? format = null)
    {
        if (groupId == Guid.Empty)
        {
            throw new ArgumentException("Group id is required.", nameof(groupId));
        }

        return new Game(Guid.CreateVersion7(), groupId, startsAt.ToUniversalTime(), createdAt.ToUniversalTime())
        {
            Format = format ?? MatchFormat.Default
        };
    }

    public void SetOwnFormat(MatchFormat format)
    {
        Format = format;
        HasOwnFormat = true;
    }

    public void FollowGroupFormat(MatchFormat format)
    {
        if (!HasOwnFormat)
        {
            Format = format;
        }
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
        EnsureSupportedTeamCount(count);

        if (_teams.Count > 0)
        {
            throw new InvalidOperationException("Teams are already formed.");
        }

        AddTeams(1, count);
    }

    public void SetTeams(IReadOnlyList<IReadOnlyCollection<Member>> lineups)
    {
        if (_teams.Count == 0)
        {
            FormTeams(lineups.Count);
        }
        else if (_teams.Count != lineups.Count)
        {
            ChangeTeamCount(lineups.Count);
        }

        var memberIds = lineups.SelectMany(lineup => lineup).Select(member => member.Id).ToHashSet();
        _players.RemoveAll(player => !memberIds.Contains(player.MemberId));

        foreach (var (index, lineup) in lineups.Index())
        {
            var team = _teams.Single(team => team.Number == index + 1);

            foreach (var member in lineup)
            {
                AssignPlayer(member, team);
            }
        }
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

    public bool TryMovePlayer(Member member, Team team)
    {
        EnsureOwnTeam(team);
        var currentTeamId = _players.SingleOrDefault(player => player.MemberId == member.Id)?.TeamId;

        if (currentTeamId is { } teamId && teamId != team.Id)
        {
            var remaining = CountPlayers(teamId) - 1;

            if (remaining == 0 || CountPlayers(team.Id) + 1 - remaining > MaxSizeGapAfterMove)
            {
                return false;
            }
        }

        AssignPlayer(member, team);

        return true;
    }

    public void RemovePlayer(Guid memberId) =>
        _players.RemoveAll(player => player.MemberId == memberId);

    private int CountPlayers(Guid teamId) => _players.Count(player => player.TeamId == teamId);

    private void ChangeTeamCount(int count)
    {
        EnsureSupportedTeamCount(count);
        _teams.RemoveAll(team => team.Number > count);
        AddTeams(_teams.Count + 1, count);
    }

    private void AddTeams(int firstNumber, int lastNumber) =>
        _teams.AddRange(Enumerable.Range(firstNumber, lastNumber - firstNumber + 1)
            .Select(number => new Team(Guid.CreateVersion7(), GroupId, Id, number)));

    internal static void EnsureSupportedTeamCount(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, MinTeams);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxTeams);
    }

    private void EnsureSameGroup(Member member)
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
