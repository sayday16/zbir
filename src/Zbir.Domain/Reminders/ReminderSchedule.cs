namespace Zbir.Domain.Reminders;

public sealed class ReminderSchedule
{
    public static readonly TimeOnly EndTime = new(21, 0);

    private ReminderSchedule(Guid groupId)
    {
        GroupId = groupId;
    }

    public Guid GroupId { get; private set; }

    public DayOfWeek Day { get; private set; }

    public TimeOnly Time { get; private set; }

    public DateTimeOffset ActiveFrom { get; private set; }

    public static ReminderSchedule Create(Guid groupId, DayOfWeek day, TimeOnly time, DateTimeOffset activeFrom)
    {
        if (groupId == Guid.Empty)
        {
            throw new ArgumentException("Group id is required.", nameof(groupId));
        }

        var schedule = new ReminderSchedule(groupId);
        schedule.Change(day, time, activeFrom);

        return schedule;
    }

    public void Change(DayOfWeek day, TimeOnly time, DateTimeOffset activeFrom)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(time, EndTime);
        Day = day;
        Time = time;
        ActiveFrom = activeFrom.ToUniversalTime();
    }

    public static DateTimeOffset GetEnd(DateOnly date) => KyivTime.FromLocal(date.ToDateTime(EndTime));

    public DateOnly? FindDueDate(DateTimeOffset now)
    {
        var localNow = KyivTime.ToLocal(now);
        var date = DateOnly.FromDateTime(localNow);
        var time = TimeOnly.FromDateTime(localNow);
        var isDue = localNow.DayOfWeek == Day && time >= Time && time < EndTime;

        return isDue && KyivTime.FromLocal(date.ToDateTime(Time)) >= ActiveFrom ? date : null;
    }
}
