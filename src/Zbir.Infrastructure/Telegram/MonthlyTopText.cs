using Zbir.Domain.Statistics;
using Zbir.Infrastructure.Statistics;

namespace Zbir.Infrastructure.Telegram;

internal static class MonthlyTopText
{
    private static readonly string[] MonthNames =
    [
        "січень", "лютий", "березень", "квітень", "травень", "червень",
        "липень", "серпень", "вересень", "жовтень", "листопад", "грудень"
    ];

    public static string? Format(DateOnly month, MonthLeaders leaders)
    {
        var names = leaders.Players.ToDictionary(player => player.MemberId, player => player.DisplayName);
        string[] sections =
        [
            .. FormatSection("Голи", leaders.Scorers, names),
            .. FormatSection("Перемоги", leaders.Winners, names)
        ];

        return sections.Length == 0
            ? null
            : $"Топ-{MonthlyTop.PlaceCount} за {MonthNames[month.Month - 1]} {month.Year}\n\n"
                + string.Join("\n\n", sections);
    }

    private static IEnumerable<string> FormatSection(
        string title,
        IReadOnlyList<LeaderRow> leaders,
        Dictionary<Guid, string> names)
    {
        string[] places =
        [
            .. leaders
                .Where(leader => leader.Place <= MonthlyTop.PlaceCount)
                .GroupBy(leader => (leader.Place, leader.Value))
                .Select(place =>
                    $"{place.Key.Place}. {string.Join(", ", place.Select(leader => names[leader.MemberId]))}: {place.Key.Value}")
        ];

        return places.Length == 0 ? [] : [$"{title}:\n{string.Join('\n', places)}"];
    }
}
