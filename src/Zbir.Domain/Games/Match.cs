namespace Zbir.Domain.Games;

public sealed class Match
{
    public const int OpeningNumber = 1;

    private readonly List<MatchPlayer> _players = [];
    private readonly List<Goal> _goals = [];

    private Match(
        Guid id,
        Guid groupId,
        Guid gameId,
        int number,
        Guid firstTeamId,
        Guid secondTeamId,
        DateTimeOffset? startedAt,
        TimeSpan? duration,
        bool isFinished)
    {
        Id = id;
        GroupId = groupId;
        GameId = gameId;
        Number = number;
        FirstTeamId = firstTeamId;
        SecondTeamId = secondTeamId;
        StartedAt = startedAt;
        Duration = duration;
        IsFinished = isFinished;
        Format = MatchFormat.Default;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public Guid GameId { get; private set; }

    public int Number { get; private set; }

    public Guid FirstTeamId { get; private set; }

    public Guid SecondTeamId { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public TimeSpan? Duration { get; private set; }

    public bool IsFinished { get; private set; }

    public MatchFormat Format { get; private set; }

    public bool MustHaveWinner { get; private set; }

    public IReadOnlyCollection<MatchPlayer> Players => _players;

    public IReadOnlyCollection<Goal> Goals => _goals;

    public MatchScore Score => CalculateScore(_goals.Select(goal => SideOf(goal.MemberId)));

    public Guid? WinnerTeamId => IsFinished && Score.Winner is { } side ? TeamIdOf(side) : null;

    private bool NeedsGoldenGoal => MustHaveWinner && Score.IsDraw;

    public static Match Start(
        Game game,
        int number,
        Team firstTeam,
        Team secondTeam,
        DateTimeOffset startedAt,
        Guid? id = null)
    {
        var match = Create(game, number, firstTeam, secondTeam, startedAt.ToUniversalTime(), id);
        var firstLineup = LineupOf(game, firstTeam);
        var secondLineup = LineupOf(game, secondTeam);

        EnsureValidLineups(firstLineup, secondLineup);
        match.SetPlayers(firstLineup, secondLineup);

        return match;
    }

    public static Match RecordPlayed(
        Game game,
        int number,
        Team firstTeam,
        Team secondTeam,
        MatchReport report,
        Guid? id = null)
    {
        var match = Create(game, number, firstTeam, secondTeam, startedAt: null, id);
        match.Apply(report);

        return match;
    }

    public void ScoreGoal(Guid memberId, TimeSpan elapsed)
    {
        EnsureInProgress();
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);

        var isGoldenGoal = elapsed >= Format.RegularTime;

        if (isGoldenGoal && !NeedsGoldenGoal)
        {
            throw new InvalidOperationException("Regular time is over.");
        }

        if (_goals.Any(goal => goal.Elapsed >= elapsed))
        {
            throw new ArgumentException("Goal must be later than the previous one.", nameof(elapsed));
        }

        SideOf(memberId);
        _goals.Add(new Goal(Guid.CreateVersion7(), Id, memberId, GroupId, elapsed));

        if (isGoldenGoal || Score.Highest == Format.GoalLimit)
        {
            Finish(elapsed);
        }
    }

    public bool TryFinishByTime(TimeSpan elapsed)
    {
        EnsureInProgress();

        if (elapsed < Format.RegularTime || NeedsGoldenGoal)
        {
            return false;
        }

        Finish(Format.RegularTime);

        return true;
    }

    public void UndoLastGoal()
    {
        if (_goals.Count == 0 || _goals.Any(goal => goal.Elapsed is null))
        {
            throw new InvalidOperationException("There is no live goal to undo.");
        }

        var lastGoal = _goals.MaxBy(goal => goal.Elapsed)!;
        _goals.Remove(lastGoal);

        if (lastGoal.Elapsed == Duration || NeedsGoldenGoal)
        {
            Duration = null;
            IsFinished = false;
        }
    }

    public void Correct(MatchReport report)
    {
        if (!IsFinished)
        {
            throw new InvalidOperationException("Only a finished match can be corrected.");
        }

        Apply(report);
    }

    private static Match Create(
        Game game,
        int number,
        Team firstTeam,
        Team secondTeam,
        DateTimeOffset? startedAt,
        Guid? id)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, OpeningNumber);
        game.EnsureOwnTeam(firstTeam);
        game.EnsureOwnTeam(secondTeam);

        if (firstTeam.Id == secondTeam.Id)
        {
            throw new ArgumentException("A team cannot play against itself.", nameof(secondTeam));
        }

        return new Match(
            id ?? Guid.CreateVersion7(),
            game.GroupId,
            game.Id,
            number,
            firstTeam.Id,
            secondTeam.Id,
            startedAt,
            duration: null,
            isFinished: false)
        {
            Format = game.Format,
            MustHaveWinner = number == OpeningNumber && game.Teams.Count > Game.MinTeams
        };
    }

    private static Guid[] LineupOf(Game game, Team team) =>
        [.. game.Players.Where(player => player.TeamId == team.Id).Select(player => player.MemberId)];

    private static MatchScore CalculateScore(IEnumerable<MatchSide> scoringSides)
    {
        var sides = scoringSides.ToList();

        return new MatchScore(
            sides.Count(side => side == MatchSide.First),
            sides.Count(side => side == MatchSide.Second));
    }

    private static void EnsureValidLineups(Guid[] firstLineup, Guid[] secondLineup)
    {
        if (firstLineup.Length == 0 || secondLineup.Length == 0)
        {
            throw new ArgumentException("Both teams need at least one player.");
        }

        if (firstLineup.Concat(secondLineup).Distinct().Count() != firstLineup.Length + secondLineup.Length)
        {
            throw new ArgumentException("A player can be in a match only once.");
        }
    }

    private void Apply(MatchReport report)
    {
        if (report.FirstLineup.Concat(report.SecondLineup).Any(member => member.GroupId != GroupId))
        {
            throw new ArgumentException("Member belongs to another group.", nameof(report));
        }

        Guid[] firstLineup = [.. report.FirstLineup.Select(member => member.Id)];
        Guid[] secondLineup = [.. report.SecondLineup.Select(member => member.Id)];

        EnsureValidLineups(firstLineup, secondLineup);
        EnsureValidResult(report, firstLineup, secondLineup);

        _goals.Clear();
        SetPlayers(firstLineup, secondLineup);
        _goals.AddRange(report.Goals.Select(
            goal => new Goal(Guid.CreateVersion7(), Id, goal.MemberId, GroupId, goal.Elapsed)));
        Duration = report.Duration;
        IsFinished = true;
    }

    private void EnsureValidResult(MatchReport report, Guid[] firstLineup, Guid[] secondLineup)
    {
        if (report.Goals.Any(goal => !firstLineup.Contains(goal.MemberId) && !secondLineup.Contains(goal.MemberId)))
        {
            throw new ArgumentException("Goal scorer is not in the match.", nameof(report));
        }

        var score = CalculateScore(report.Goals.Select(
            goal => firstLineup.Contains(goal.MemberId) ? MatchSide.First : MatchSide.Second));

        if (score.Highest > Format.GoalLimit || score.IsDraw && score.Highest == Format.GoalLimit)
        {
            throw new ArgumentException("A match ends when one team reaches the goal limit.", nameof(report));
        }

        if (MustHaveWinner && score.IsDraw)
        {
            throw new ArgumentException("The opening match cannot end in a draw.", nameof(report));
        }

        EnsureValidDuration(report, score);
    }

    private void EnsureValidDuration(MatchReport report, MatchScore score)
    {
        if (report.Duration <= TimeSpan.Zero)
        {
            throw new ArgumentException("Duration must be positive.", nameof(report));
        }

        if (report.Duration > Format.RegularTime && !(MustHaveWinner && score.Difference == 1))
        {
            throw new ArgumentException("Only a golden goal can extend a match.", nameof(report));
        }

        if (report.Goals.Any(goal => goal.Elapsed < TimeSpan.Zero || goal.Elapsed > report.Duration))
        {
            throw new ArgumentException("Goal time is outside the match.", nameof(report));
        }
    }

    private void SetPlayers(Guid[] firstLineup, Guid[] secondLineup)
    {
        _players.RemoveAll(player =>
            !firstLineup.Contains(player.MemberId) && !secondLineup.Contains(player.MemberId));

        SetSide(firstLineup, MatchSide.First);
        SetSide(secondLineup, MatchSide.Second);
    }

    private void SetSide(Guid[] lineup, MatchSide side)
    {
        foreach (var memberId in lineup)
        {
            var player = _players.SingleOrDefault(player => player.MemberId == memberId);

            if (player is null)
            {
                _players.Add(new MatchPlayer(Id, memberId, GroupId, side));
            }
            else
            {
                player.MoveTo(side);
            }
        }
    }

    private MatchSide SideOf(Guid memberId) =>
        _players.SingleOrDefault(player => player.MemberId == memberId)?.Side
        ?? throw new ArgumentException("Player is not in the match.", nameof(memberId));

    private Guid TeamIdOf(MatchSide side) => side == MatchSide.First ? FirstTeamId : SecondTeamId;

    private void Finish(TimeSpan duration)
    {
        Duration = duration;
        IsFinished = true;
    }

    private void EnsureInProgress()
    {
        if (IsFinished)
        {
            throw new InvalidOperationException("Match is already finished.");
        }
    }
}
