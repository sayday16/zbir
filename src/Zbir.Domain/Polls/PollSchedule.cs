namespace Zbir.Domain.Polls;

public sealed class PollSchedule
{
    private const int DaysInWeek = 7;

    private PollSchedule(Guid groupId)
    {
        GroupId = groupId;
    }

    public Guid GroupId { get; private set; }

    public DayOfWeek PollDay { get; private set; }

    public TimeOnly PollTime { get; private set; }

    public DayOfWeek GameDay { get; private set; }

    public TimeOnly GameTime { get; private set; }

    public static PollSchedule Create(
        Guid groupId,
        DayOfWeek pollDay,
        TimeOnly pollTime,
        DayOfWeek gameDay,
        TimeOnly gameTime)
    {
        if (groupId == Guid.Empty)
        {
            throw new ArgumentException("Group id is required.", nameof(groupId));
        }

        var schedule = new PollSchedule(groupId);
        schedule.Change(pollDay, pollTime, gameDay, gameTime);

        return schedule;
    }

    public void Change(DayOfWeek pollDay, TimeOnly pollTime, DayOfWeek gameDay, TimeOnly gameTime)
    {
        PollDay = pollDay;
        PollTime = pollTime;
        GameDay = gameDay;
        GameTime = gameTime;
    }

    public DateTimeOffset? FindGameToPoll(DateTimeOffset now)
    {
        var pollAt = FindLastPoll(KyivTime.ToLocal(now));
        var gameAt = KyivTime.FromLocal(FindNext(GameDay, GameTime, pollAt));

        return now < gameAt ? gameAt : null;
    }

    public DateTimeOffset FindNextGame(DateTimeOffset now) =>
        KyivTime.FromLocal(FindNext(GameDay, GameTime, KyivTime.ToLocal(now)));

    private DateTime FindLastPoll(DateTime localNow) =>
        FindNext(PollDay, PollTime, localNow).AddDays(-DaysInWeek);

    private static DateTime FindNext(DayOfWeek day, TimeOnly time, DateTime after)
    {
        var daysAhead = (day - after.DayOfWeek + DaysInWeek) % DaysInWeek;
        var candidate = after.Date.AddDays(daysAhead).Add(time.ToTimeSpan());

        return candidate > after ? candidate : candidate.AddDays(DaysInWeek);
    }
}
