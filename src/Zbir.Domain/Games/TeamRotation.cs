namespace Zbir.Domain.Games;

public static class TeamRotation
{
    public static (Team First, Team Second)? NextPair(
        IReadOnlyCollection<Team> teams,
        IReadOnlyCollection<Match> matches)
    {
        if (matches.Any(match => !match.IsFinished))
        {
            throw new InvalidOperationException("Finish the current match first.");
        }

        var orderedTeams = teams.OrderBy(team => team.Number).ToList();
        var history = matches.OrderByDescending(match => match.Number).ToList();

        if (history.Count == 0 || orderedTeams.Count == Game.MinTeams)
        {
            return orderedTeams.Count < 2 ? null : (orderedTeams[0], orderedTeams[1]);
        }

        var lastMatch = history[0];
        var stayingTeamId = lastMatch.WinnerTeamId ?? FresherTeamId(lastMatch, history);
        var enteringTeam = orderedTeams
            .Where(team => !HasTeam(lastMatch, team.Id))
            .MinBy(team => LastMatchNumber(team.Id, history));

        return stayingTeamId is null || enteringTeam is null
            ? null
            : (orderedTeams.Single(team => team.Id == stayingTeamId), enteringTeam);
    }

    private static Guid? FresherTeamId(Match lastMatch, List<Match> history)
    {
        var firstStreak = StreakOnField(lastMatch.FirstTeamId, history);
        var secondStreak = StreakOnField(lastMatch.SecondTeamId, history);

        if (firstStreak == secondStreak)
        {
            return null;
        }

        return firstStreak < secondStreak ? lastMatch.FirstTeamId : lastMatch.SecondTeamId;
    }

    private static int StreakOnField(Guid teamId, List<Match> history) =>
        history.TakeWhile(match => HasTeam(match, teamId)).Count();

    private static int LastMatchNumber(Guid teamId, List<Match> history) =>
        history.FirstOrDefault(match => HasTeam(match, teamId))?.Number ?? 0;

    private static bool HasTeam(Match match, Guid teamId) =>
        match.FirstTeamId == teamId || match.SecondTeamId == teamId;
}
