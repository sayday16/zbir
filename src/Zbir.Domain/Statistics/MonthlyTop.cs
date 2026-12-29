namespace Zbir.Domain.Statistics;

public static class MonthlyTop
{
    public const int PlaceCount = 3;

    public static readonly TimeOnly StartTime = new(12, 0);
    public static readonly TimeOnly EndTime = new(21, 0);

    public static DateOnly? FindDueMonth(DateTimeOffset now)
    {
        var localNow = KyivTime.ToLocal(now);
        var time = TimeOnly.FromDateTime(localNow);
        var isDue = localNow.Day == 1 && time >= StartTime && time < EndTime;

        return isDue ? DateOnly.FromDateTime(localNow).AddMonths(-1) : null;
    }

    public static DateTimeOffset GetEnd(DateOnly month) =>
        KyivTime.FromLocal(new DateOnly(month.Year, month.Month, 1).AddMonths(1).ToDateTime(EndTime));
}
