using Zbir.Domain.Games;

namespace Zbir.Infrastructure.Games;

internal static class GameRules
{
    private static readonly TimeSpan MaxElapsed = TimeSpan.FromHours(24);

    public static T Apply<T>(Func<T> change)
    {
        try
        {
            return change();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            throw new GameException(GameErrorKind.Invalid, GameErrors.RuleViolation, exception.Message);
        }
    }

    public static void Apply(Action change) => Apply(() =>
    {
        change();

        return true;
    });

    public static Team FindTeam(this Game game, Guid teamId) =>
        game.Teams.SingleOrDefault(team => team.Id == teamId)
        ?? throw new GameException(GameErrorKind.Invalid, GameErrors.TeamNotFound);

    public static TimeSpan ToElapsed(long milliseconds) =>
        milliseconds >= 0 && milliseconds <= MaxElapsed.TotalMilliseconds
            ? TimeSpan.FromMilliseconds(milliseconds)
            : throw new GameException(GameErrorKind.Invalid, GameErrors.TimeOutOfRange);

    public static int NextNumber(this IEnumerable<Match> matches) =>
        matches.Select(match => match.Number).DefaultIfEmpty(Match.OpeningNumber - 1).Max() + 1;
}
