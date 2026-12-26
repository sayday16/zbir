using System.Globalization;
using Zbir.Domain.Reminders;

namespace Zbir.Domain.Tests.Reminders;

public class ReminderScheduleTests
{
    private readonly ReminderSchedule _schedule = ReminderSchedule.Create(
        Guid.NewGuid(),
        DayOfWeek.Tuesday,
        new TimeOnly(13, 0),
        Kyiv("2026-01-01T12:00"));

    [Theory]
    [InlineData("2026-01-20T12:59", false)]
    [InlineData("2026-01-20T13:00", true)]
    [InlineData("2026-01-20T20:59", true)]
    [InlineData("2026-01-20T21:00", false)]
    [InlineData("2026-01-21T13:00", false)]
    [InlineData("2026-07-21T13:00", true)]
    public void FindDueDate_KyivTime_ReturnsDateOnlyInsideWindow(string now, bool isDue)
    {
        var expected = isDue ? DateOnly.FromDateTime(DateTime.Parse(now, CultureInfo.InvariantCulture)) : (DateOnly?)null;

        Assert.Equal(expected, _schedule.FindDueDate(Kyiv(now)));
    }

    [Fact]
    public void FindDueDate_TurnedOnAfterTime_WaitsForNextWeek()
    {
        _schedule.Change(DayOfWeek.Tuesday, new TimeOnly(13, 0), Kyiv("2026-01-20T14:00"));

        Assert.Null(_schedule.FindDueDate(Kyiv("2026-01-20T14:05")));
        Assert.Equal(new DateOnly(2026, 1, 27), _schedule.FindDueDate(Kyiv("2026-01-27T13:00")));
    }

    [Fact]
    public void Change_TimeAfterEnd_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => _schedule.Change(DayOfWeek.Tuesday, ReminderSchedule.EndTime, Kyiv("2026-01-01T12:00")));
    }

    [Fact]
    public void Reminder_FinishedTwice_Throws()
    {
        var round = ReminderRound.Create(Guid.NewGuid(), new DateOnly(2026, 1, 20));
        var reminder = Reminder.Start(round, Guid.NewGuid(), 2000, Kyiv("2026-01-20T13:00"));
        reminder.Finish(ReminderStatus.Sent);

        Assert.Throws<InvalidOperationException>(() => reminder.Finish(ReminderStatus.Rejected));
    }

    private static DateTimeOffset Kyiv(string localTime) =>
        KyivTime.FromLocal(DateTime.Parse(localTime, CultureInfo.InvariantCulture));
}
