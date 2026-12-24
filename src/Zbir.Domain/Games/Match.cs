namespace Zbir.Domain.Games;

public sealed class Match
{
    public const int OpeningNumber = 1;

    private readonly List<MatchPlayer> _players = [];
    private readonly List<Goal> _goals = [];
    private readonly List<Substitution> _substitutions = [];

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

    public DateTimeOffset? PausedAt { get; private set; }

    public TimeSpan PausedTime { get; private set; }

    public bool IsFinished { get; private set; }

    public MatchFormat Format { get; private set; }

    public bool MustHaveWinner { get; private set; }

    public IReadOnlyCollection<MatchPlayer> Players => _players;

    public IReadOnlyCollection<Goal> Goals => _goals;

    public IReadOnlyCollection<Substitution> Substitutions => _substitutions;

    public MatchScore Score => CalculateScore(_goals.Select(goal => SideOf(goal.MemberId)));

    public Guid? WinnerTeamId => IsFinished && Score.Winner is { } side ? TeamIdOf(side) : null;

    private bool NeedsGoldenGoal => MustHaveWinner && Score.IsDraw;

    public static Match Start(
        Game game,
        int number,
        Team firstTeam,
        Team secondTeam,
        DateTimeOffset startedAt,
        Guid? id = null,
        IReadOnlyCollection<Guid>? bench = null)
    {
        var match = Create(game, number, firstTeam, secondTeam, startedAt.ToUniversalTime(), id);
        var firstLineup = LineupOf(game, firstTeam);
        var secondLineup = LineupOf(game, secondTeam);

        EnsureValidLineups(firstLineup, secondLineup);
        match.SetPlayers(firstLineup, secondLineup);

        if (bench is not null)
        {
            Guid[] starters =
            [
                .. StartersOf(firstLineup, bench).Take(match.Format.PlayersOnField),
                .. StartersOf(secondLineup, bench).Take(match.Format.PlayersOnField)
            ];
            match.SetBench([.. firstLineup.Concat(secondLineup).Except(starters)]);
        }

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
        EnsureClockRuns();
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);

        var isGoldenGoal = elapsed >= Format.RegularTime;

        if (isGoldenGoal && !NeedsGoldenGoal)
        {
            throw new InvalidOperationException("Regular time is over.");
        }

        EnsureLatest(elapsed);
        EnsureOnField(memberId);
        _goals.Add(new Goal(Guid.CreateVersion7(), Id, memberId, GroupId, elapsed));

        if (isGoldenGoal || Score.Highest == Format.GoalLimit)
        {
            Finish(elapsed);
        }
    }

    public bool TryFinishByTime(TimeSpan elapsed)
    {
        EnsureClockRuns();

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

    public void Substitute(Game game, Guid outMemberId, Guid inMemberId, TimeSpan elapsed)
    {
        EnsureInProgress();
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);

        if (elapsed >= Format.RegularTime && !NeedsGoldenGoal)
        {
            throw new InvalidOperationException("Regular time is over.");
        }

        EnsureLatest(elapsed);
        EnsureOnField(outMemberId);

        if (_players.All(player => player.MemberId != inMemberId))
        {
            AddGuest(game, inMemberId, SideOf(outMemberId));
        }
        else if (SideOf(outMemberId) != SideOf(inMemberId) || IsOnField(inMemberId))
        {
            throw new ArgumentException("Player is not on the bench of the same team.", nameof(inMemberId));
        }

        _substitutions.Add(new Substitution(Guid.CreateVersion7(), Id, GroupId, outMemberId, inMemberId, elapsed));
    }

    public void UndoLastSubstitution()
    {
        EnsureInProgress();
        var last = _substitutions.MaxBy(substitution => substitution.Elapsed);

        if (last is null || _goals.Any(goal => goal.Elapsed is null || goal.Elapsed >= last.Elapsed))
        {
            throw new InvalidOperationException("There is no substitution to undo.");
        }

        _substitutions.Remove(last);
        _players.RemoveAll(player =>
            player.IsGuest
            && player.MemberId == last.InMemberId
            && !_substitutions.Any(substitution => substitution.Involves(player.MemberId)));
    }

    public void Pause(DateTimeOffset pausedAt)
    {
        EnsureClockRuns();
        var elapsed = pausedAt - StartedAt - PausedTime;

        if (elapsed < TimeSpan.Zero || (elapsed >= Format.RegularTime && !NeedsGoldenGoal))
        {
            throw new ArgumentException("Match can be paused only while its time is running.", nameof(pausedAt));
        }

        PausedAt = pausedAt.ToUniversalTime();
    }

    public void Resume(DateTimeOffset resumedAt)
    {
        EnsureInProgress();

        if (PausedAt is not { } pausedAt)
        {
            throw new InvalidOperationException("Match is not paused.");
        }

        if (resumedAt < pausedAt)
        {
            throw new ArgumentException("Match cannot resume before the pause.", nameof(resumedAt));
        }

        PausedTime += resumedAt - pausedAt;
        PausedAt = null;
    }

    public bool HasPlayed(Guid memberId) =>
        _players.Any(player => player.MemberId == memberId && !player.StartsOnBench)
        || _substitutions.Any(substitution => substitution.InMemberId == memberId);

    public TimeSpan? PlayTimeOf(Guid memberId)
    {
        if (Duration is not { } duration)
        {
            return null;
        }

        var total = TimeSpan.Zero;
        var enteredAt = _players.Any(player => player.MemberId == memberId && !player.StartsOnBench)
            ? TimeSpan.Zero
            : (TimeSpan?)null;

        foreach (var substitution in _substitutions.OrderBy(substitution => substitution.Elapsed))
        {
            if (substitution.InMemberId == memberId)
            {
                enteredAt = substitution.Elapsed;
            }
            else if (substitution.OutMemberId == memberId && enteredAt is { } start)
            {
                total += substitution.Elapsed - start;
                enteredAt = null;
            }
        }

        return enteredAt is { } lastStart ? total + duration - lastStart : total;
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
        EnsureValidSubstitutions(report, firstLineup, secondLineup);

        _goals.Clear();
        _substitutions.Clear();
        SetPlayers(firstLineup, secondLineup);
        SetBench(report.Bench);
        _goals.AddRange(report.Goals.Select(
            goal => new Goal(Guid.CreateVersion7(), Id, goal.MemberId, GroupId, goal.Elapsed)));
        _substitutions.AddRange(report.Substitutions.Select(substitution => new Substitution(
            Guid.CreateVersion7(),
            Id,
            GroupId,
            substitution.OutMemberId,
            substitution.InMemberId,
            substitution.Elapsed)));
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

    private void EnsureValidSubstitutions(MatchReport report, Guid[] firstLineup, Guid[] secondLineup)
    {
        if (report.Bench.Except(firstLineup).Except(secondLineup).Any())
        {
            throw new ArgumentException("Player on the bench is not in the match.", nameof(report));
        }

        var fieldLimit = _players
            .Where(player => !player.StartsOnBench)
            .GroupBy(player => player.Side)
            .Select(side => side.Count())
            .Append(Format.PlayersOnField)
            .Max();
        var fields = new[] { firstLineup, secondLineup }
            .Select(lineup => (Lineup: lineup, OnField: StartersOf(lineup, report.Bench).ToHashSet()))
            .ToArray();

        if (fields.Any(field => field.OnField.Count == 0 || field.OnField.Count > fieldLimit))
        {
            throw new ArgumentException("Wrong number of players on the field.", nameof(report));
        }

        var played = fields.SelectMany(field => field.OnField).ToHashSet();
        var previous = TimeSpan.MinValue;

        foreach (var substitution in report.Substitutions.OrderBy(substitution => substitution.Elapsed))
        {
            var (lineup, onField) = fields.FirstOrDefault(field => field.Lineup.Contains(substitution.OutMemberId));

            if (lineup is null
                || !lineup.Contains(substitution.InMemberId)
                || !onField.Remove(substitution.OutMemberId)
                || !onField.Add(substitution.InMemberId)
                || substitution.OutMemberId == substitution.InMemberId)
            {
                throw new ArgumentException("Substitution does not match the players on the field.", nameof(report));
            }

            if (substitution.Elapsed < TimeSpan.Zero
                || substitution.Elapsed <= previous
                || substitution.Elapsed > report.Duration)
            {
                throw new ArgumentException("Substitution time is wrong.", nameof(report));
            }

            previous = substitution.Elapsed;
            played.Add(substitution.InMemberId);
        }

        if (report.Goals.Any(goal => !played.Contains(goal.MemberId)))
        {
            throw new ArgumentException("Goal scorer stayed on the bench.", nameof(report));
        }
    }

    private static IEnumerable<Guid> StartersOf(Guid[] lineup, IReadOnlyCollection<Guid> bench) =>
        lineup.Where(memberId => !bench.Contains(memberId));

    private void SetBench(IReadOnlyCollection<Guid> bench)
    {
        foreach (var player in _players)
        {
            player.SetStartsOnBench(bench.Contains(player.MemberId));
        }

        if (_players.Where(player => !player.StartsOnBench).Select(player => player.Side).Distinct().Count() < 2)
        {
            throw new ArgumentException("Both teams need at least one player on the field.", nameof(bench));
        }
    }

    private void AddGuest(Game game, Guid memberId, MatchSide side)
    {
        if (game.Id != GameId || game.Players.All(player => player.MemberId != memberId))
        {
            throw new ArgumentException("Guest must play for another team of the same game.", nameof(memberId));
        }

        _players.Add(MatchPlayer.Guest(Id, memberId, GroupId, side));
    }

    private void EnsureClockRuns()
    {
        EnsureInProgress();

        if (PausedAt is not null)
        {
            throw new InvalidOperationException("Match is paused.");
        }
    }

    private void EnsureLatest(TimeSpan elapsed)
    {
        if (_goals.Any(goal => goal.Elapsed >= elapsed)
            || _substitutions.Any(substitution => substitution.Elapsed >= elapsed))
        {
            throw new ArgumentException("Event must be later than the previous one.", nameof(elapsed));
        }
    }

    private bool IsOnField(Guid memberId) =>
        _substitutions
            .Where(substitution => substitution.Involves(memberId))
            .MaxBy(substitution => substitution.Elapsed) is { } last
            ? last.InMemberId == memberId
            : _players.Any(player => player.MemberId == memberId && !player.StartsOnBench);

    private void EnsureOnField(Guid memberId)
    {
        SideOf(memberId);

        if (!IsOnField(memberId))
        {
            throw new ArgumentException("Player is on the bench.", nameof(memberId));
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
