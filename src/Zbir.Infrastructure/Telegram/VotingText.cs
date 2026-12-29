using System.Globalization;
using Zbir.Domain;
using Zbir.Domain.Voting;

namespace Zbir.Infrastructure.Telegram;

internal static class VotingText
{
    public static string FormatOpened(DateTimeOffset gameStartsAt)
    {
        var end = KyivTime.ToLocal(PlayerVoting.GetEnd(gameStartsAt))
            .ToString("HH:mm, dd.MM", CultureInfo.InvariantCulture);

        return $"Обираємо гравця вечора! Голосування триває до {end}.\n\n"
            + "Натисни «Гра» в особистому чаті з ботом, відкрий цю гру та вкладку «Гравець»."
            + " Голосують ті, хто прийшов, за себе не можна. Хто за кого голосував, не побачить ніхто.";
    }

    public static string? FormatResult(IReadOnlyList<string> winnerNames, int votes) => winnerNames switch
    {
        [] => null,
        [var name] => $"Гравець вечора: {name}, {FormatVotes(votes)}.",
        _ => $"Гравці вечора: {string.Join(", ", winnerNames)}, по {FormatVotes(votes)}."
    };

    private static string FormatVotes(int count) => (count % 10, count % 100) switch
    {
        (1, not 11) => $"{count} голос",
        ( >= 2 and <= 4, not (>= 12 and <= 14)) => $"{count} голоси",
        _ => $"{count} голосів"
    };
}
