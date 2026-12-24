using Zbir.Domain.Games;

namespace Zbir.Infrastructure.Games;

public sealed record MatchFormatState(int Minutes, int? GoalLimit, int PlayersOnField)
{
    internal static MatchFormatState From(MatchFormat format) =>
        new(format.Minutes, format.GoalLimit, format.PlayersOnField);

    internal MatchFormat ToFormat()
    {
        try
        {
            return new MatchFormat(Minutes, GoalLimit, PlayersOnField);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new GameException(GameErrorKind.Invalid, GameErrors.FormatInvalid, exception.Message);
        }
    }
}
