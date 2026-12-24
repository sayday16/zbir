using Zbir.Domain.Games;

namespace Zbir.Domain.Tests.Games;

public class PauseTests
{
    private readonly Evening _evening = new();

    [Fact]
    public void Resume_AfterTwoPauses_AddsPausedTime()
    {
        var match = StartMatch();

        match.Pause(At(1));
        match.Resume(At(3));
        match.Pause(At(8));
        match.Resume(At(9));

        Assert.Null(match.PausedAt);
        Assert.Equal(TimeSpan.FromMinutes(3), match.PausedTime);
    }

    [Fact]
    public void Pause_BlocksGoalsAndFinish()
    {
        var match = StartMatch();
        match.Pause(At(1));

        Assert.Throws<InvalidOperationException>(() => match.ScoreGoal(_evening.Player(1).Id, TimeSpan.FromMinutes(1)));
        Assert.Throws<InvalidOperationException>(() => match.TryFinishByTime(TimeSpan.FromMinutes(7)));
        Assert.Throws<InvalidOperationException>(() => match.Pause(At(2)));
    }

    [Fact]
    public void Pause_WhenClockDoesNotRun_Throws()
    {
        var match = StartMatch();

        Assert.Throws<ArgumentException>(() => match.Pause(At(-1)));
        Assert.Throws<ArgumentException>(() => match.Pause(At(7)));
        Assert.Throws<InvalidOperationException>(() => match.Resume(At(1)));
        match.TryFinishByTime(TimeSpan.FromMinutes(7));
        Assert.Throws<InvalidOperationException>(() => match.Pause(At(1)));
    }

    [Fact]
    public void Pause_BeforeGoldenGoal_IsAllowed()
    {
        var match = StartMatch(number: 1);

        match.Pause(At(8));

        Assert.NotNull(match.PausedAt);
        Assert.Throws<ArgumentException>(() => match.Resume(At(7)));
    }

    private static DateTimeOffset At(double minutes) => Evening.StartsAt.AddMinutes(minutes);

    private Match StartMatch(int number = 2) =>
        Match.Start(_evening.Game, number, _evening.Team(1), _evening.Team(2), Evening.StartsAt);
}
