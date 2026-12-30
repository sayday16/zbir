using Zbir.Domain.Balancing;

namespace Zbir.Domain.Tests.Balancing;

public class PlayerStrengthTests
{
    private readonly List<PlayerRecord> _records = [];

    [Fact]
    public void Calculate_NoStatistics_EveryoneIsAverage()
    {
        Add(0, 0, 0);
        Add(0, 0, 0);

        Assert.Equal([0, 0], Calculate());
    }

    [Fact]
    public void Calculate_Newcomer_IsAverage()
    {
        Add(20, 15, 10);
        Add(20, 5, 2);
        Add(0, 0, 0);

        var strengths = Calculate();

        Assert.True(strengths[0] > 0);
        Assert.True(strengths[1] < 0);
        Assert.Equal(0, strengths[2]);
    }

    [Fact]
    public void Calculate_FewMatches_StaysCloserToAverage()
    {
        Add(2, 2, 2);
        Add(40, 40, 40);
        Add(40, 0, 0);

        var strengths = Calculate();

        Assert.InRange(strengths[0], 0.01, strengths[1] / 2);
    }

    [Fact]
    public void Calculate_WinsAndGoals_WeighEqually()
    {
        Add(20, 15, 5);
        Add(20, 5, 15);
        Add(20, 10, 10);

        var strengths = Calculate();

        Assert.All(strengths, strength => Assert.Equal(0, strength, precision: 9));
    }

    [Fact]
    public void Calculate_GoalsScale_DoesNotChangeWeight()
    {
        Add(20, 15, 50);
        Add(20, 5, 150);

        Assert.All(Calculate(), strength => Assert.Equal(0, strength, precision: 9));
    }

    private void Add(int matches, int wins, int goals) =>
        _records.Add(new PlayerRecord(Guid.CreateVersion7(), matches, wins, goals));

    private double[] Calculate()
    {
        var strengths = PlayerStrength.Calculate(_records);

        return [.. _records.Select(record => strengths[record.MemberId])];
    }
}
