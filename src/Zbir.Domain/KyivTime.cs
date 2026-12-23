namespace Zbir.Domain;

public static class KyivTime
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    public static DateTime ToLocal(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, Zone).DateTime;

    public static DateTimeOffset FromLocal(DateTime localTime) =>
        new DateTimeOffset(localTime, Zone.GetUtcOffset(localTime)).ToUniversalTime();
}
