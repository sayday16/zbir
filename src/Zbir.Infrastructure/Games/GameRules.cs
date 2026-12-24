using Zbir.Domain.Games;

namespace Zbir.Infrastructure.Games;

internal static class GameRules
{
    private static readonly TimeSpan MaxElapsed = TimeSpan.FromHours(24);

    public static bool IsViolation(Exception exception) =>
        exception is ArgumentException or InvalidOperationException;

    public static TimeSpan ToElapsed(long milliseconds) =>
        milliseconds >= 0 && milliseconds <= MaxElapsed.TotalMilliseconds
            ? TimeSpan.FromMilliseconds(milliseconds)
            : throw new GameException(GameErrorKind.Invalid, GameErrors.TimeOutOfRange);

    public static int NextNumber(this IEnumerable<Match> matches) =>
        matches.Select(match => match.Number).DefaultIfEmpty(Match.OpeningNumber - 1).Max() + 1;
}
