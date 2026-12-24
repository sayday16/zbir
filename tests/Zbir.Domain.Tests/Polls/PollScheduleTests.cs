using System.Globalization;
using Zbir.Domain.Polls;

namespace Zbir.Domain.Tests.Polls;

public class PollScheduleTests
{
    private readonly PollSchedule _schedule = PollSchedule.Create(
        Guid.NewGuid(),
        DayOfWeek.Sunday,
        new TimeOnly(15, 0),
        DayOfWeek.Monday,
        new TimeOnly(20, 0));

    [Theory]
    [InlineData("2026-01-18T14:59", null)]
    [InlineData("2026-01-18T15:00", "2026-01-19T20:00")]
    [InlineData("2026-01-19T00:30", "2026-01-19T20:00")]
    [InlineData("2026-01-19T19:59", "2026-01-19T20:00")]
    [InlineData("2026-01-19T20:00", null)]
    [InlineData("2026-01-22T12:00", null)]
    public void FindGameToPoll_KyivTime_ReturnsGameOnlyBetweenPollAndGame(string now, string? expected)
    {
        Assert.Equal(expected is null ? null : Kyiv(expected), _schedule.FindGameToPoll(Kyiv(now)));
    }

    [Theory]
    [InlineData("2026-03-29T15:00", "2026-03-30T17:00Z")]
    [InlineData("2026-10-25T15:00", "2026-10-26T18:00Z")]
    public void FindGameToPoll_ClockChange_KeepsKyivGameTime(string now, string expectedUtc)
    {
        Assert.Equal(
            DateTimeOffset.Parse(expectedUtc, CultureInfo.InvariantCulture),
            _schedule.FindGameToPoll(Kyiv(now)));
    }

    [Theory]
    [InlineData("2026-01-19T19:59", "2026-01-19T20:00")]
    [InlineData("2026-01-19T20:00", "2026-01-26T20:00")]
    [InlineData("2026-01-21T10:00", "2026-01-26T20:00")]
    public void FindNextGame_AnyDay_ReturnsFutureGame(string now, string expected)
    {
        Assert.Equal(Kyiv(expected), _schedule.FindNextGame(Kyiv(now)));
    }

    [Fact]
    public void FindGameToPoll_GameEarlierOnPollDay_UsesNextWeek()
    {
        _schedule.Change(DayOfWeek.Sunday, new TimeOnly(15, 0), DayOfWeek.Sunday, new TimeOnly(10, 0));

        Assert.Equal(Kyiv("2026-01-25T10:00"), _schedule.FindGameToPoll(Kyiv("2026-01-18T16:00")));
    }

    private static DateTimeOffset Kyiv(string localTime) =>
        KyivTime.FromLocal(DateTime.Parse(localTime, CultureInfo.InvariantCulture));
}
