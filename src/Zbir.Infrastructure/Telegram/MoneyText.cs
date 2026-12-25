namespace Zbir.Infrastructure.Telegram;

internal static class MoneyText
{
    public static string Format(long kopecks) =>
        kopecks % 100 == 0
            ? $"{kopecks / 100} грн"
            : $"{kopecks / 100},{kopecks % 100:00} грн";
}
