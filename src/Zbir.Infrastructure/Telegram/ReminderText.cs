using Zbir.Domain.Groups;
using Zbir.Domain.Payments;
using Zbir.Domain.Reminders;

namespace Zbir.Infrastructure.Telegram;

internal static class ReminderText
{
    public static string FormatReminder(Group group, long debtKopecks, JarConnection? jar)
    {
        var debt = $"Привіт! За футзал у групі «{group.Name}» у тебе борг {MoneyText.Format(debtKopecks)}.";
        var link = jar?.PaymentUrl is { } url ? $"\n\nПоповнити банку: {url}" : string.Empty;
        var hint = jar is null
            ? "Якщо вже оплатив(-ла), скажи організатору."
            : "Якщо вже оплатив(-ла), оплата з'явиться протягом кількох хвилин.";

        return $"{debt}{link}\n\n{hint} Перевірити: /balance";
    }

    public static string FormatReviewRequest(Group group, int waitingCount) =>
        $"У групі «{group.Name}» нерозібрані платежі: {waitingCount}. Розбери їх командою /payments, і я нагадаю боржникам."
        + $" Чекаю сьогодні до {ReminderSchedule.EndTime:HH\\:mm}.";

    public static string FormatReport(
        Group group,
        IReadOnlyCollection<string> notReminded,
        IReadOnlyCollection<string> unconfirmed)
    {
        string[] sections =
        [
            .. FormatSection($"Не вдалося нагадати цим боржникам групи «{group.Name}», напиши їм особисто:", notReminded),
            .. FormatSection($"Не знаю, чи дійшло нагадування цим боржникам групи «{group.Name}», я його не повторюю:", unconfirmed)
        ];

        return string.Join("\n\n", sections);
    }

    private static IEnumerable<string> FormatSection(string title, IReadOnlyCollection<string> debtors) =>
        debtors.Count == 0 ? [] : [$"{title}\n{string.Join('\n', debtors)}"];
}
