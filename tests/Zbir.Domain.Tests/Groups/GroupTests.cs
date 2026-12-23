using Zbir.Domain.Groups;

namespace Zbir.Domain.Tests.Groups;

public class GroupTests
{
    private static readonly DateTimeOffset KyivEvening = new(2026, 1, 15, 20, 0, 0, TimeSpan.FromHours(2));

    [Fact]
    public void Create_NameWithSpaces_TrimsName()
    {
        var group = Group.Create("  Thursday Futsal  ", KyivEvening);

        Assert.Equal("Thursday Futsal", group.Name);
    }

    [Fact]
    public void Create_NewGroup_UsesDefaultPaymentSettings()
    {
        var group = Group.Create("Thursday Futsal", KyivEvening);

        Assert.Equal(2000, group.GamePriceKopecks);
        Assert.True(group.CreditsFullNameMatch);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SetGamePrice_NotPositive_Throws(long kopecks)
    {
        var group = Group.Create("Thursday Futsal", KyivEvening);

        Assert.Throws<ArgumentOutOfRangeException>(() => group.SetGamePrice(kopecks));
    }

    [Fact]
    public void Create_LocalTime_StoresUtc()
    {
        var group = Group.Create("Thursday Futsal", KyivEvening);

        Assert.Equal(TimeSpan.Zero, group.CreatedAt.Offset);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankName_Throws(string name)
    {
        Assert.Throws<ArgumentException>(() => Group.Create(name, KyivEvening));
    }

    [Fact]
    public void Create_TooLongName_Throws()
    {
        var name = new string('a', Group.NameMaxLength + 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => Group.Create(name, KyivEvening));
    }
}
