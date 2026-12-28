using System.Globalization;
using Zbir.Domain.Statistics;

namespace Zbir.Domain.Tests.Statistics;

public class MonthlyTopTests
{
    [Theory]
    [InlineData("2027-01-01T11:59", null)]
    [InlineData("2027-01-01T12:00", "2026-12-01")]
    [InlineData("2027-01-01T20:59", "2026-12-01")]
    [InlineData("2027-01-01T21:00", null)]
    [InlineData("2027-01-02T12:00", null)]
    [InlineData("2026-12-31T12:00", null)]
    [InlineData("2027-03-01T12:00", "2027-02-01")]
    [InlineData("2027-07-01T11:59", null)]
    [InlineData("2027-07-01T12:00", "2027-06-01")]
    public void FindDueMonth_KyivTime_ReturnsPreviousMonthOnlyInsideWindow(string now, string? month)
    {
        var expected = month is null ? (DateOnly?)null : DateOnly.Parse(month, CultureInfo.InvariantCulture);

        Assert.Equal(expected, MonthlyTop.FindDueMonth(Kyiv(now)));
    }

    [Theory]
    [InlineData("2026-12-01", "2027-01-01T21:00")]
    [InlineData("2027-06-01", "2027-07-01T21:00")]
    public void GetEnd_Month_IsEveningOfNextFirstDay(string month, string end)
    {
        Assert.Equal(Kyiv(end), MonthlyTop.GetEnd(DateOnly.Parse(month, CultureInfo.InvariantCulture)));
    }

    private static DateTimeOffset Kyiv(string localTime) =>
        KyivTime.FromLocal(DateTime.Parse(localTime, CultureInfo.InvariantCulture));
}
