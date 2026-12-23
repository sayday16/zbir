using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;

namespace Zbir.Domain.Tests.Ledger;

public class LedgerTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 15, 18, 0, 0, TimeSpan.Zero);

    private readonly Member _member = Member.Create(Guid.NewGuid(), "Test Player", CreatedAt);

    [Fact]
    public void Balance_NoEntries_IsZero()
    {
        Assert.Equal(0, BalanceOf());
    }

    [Fact]
    public void Balance_TwoUnpaidCharges_AddsUp()
    {
        Assert.Equal(-4000, BalanceOf(Charge(2000), Charge(2000)));
    }

    [Fact]
    public void Balance_Overpayment_StaysOnBalance()
    {
        Assert.Equal(3000, BalanceOf(Charge(2000), Payment(5000)));
    }

    [Fact]
    public void Balance_SingleKopecks_AreExact()
    {
        var entries = Enumerable.Range(0, 1000).Select(_ => Payment(1)).Append(Charge(999));

        Assert.Equal(1, BalanceOf([.. entries]));
    }

    [Fact]
    public void Balance_OtherMemberEntries_AreIgnored()
    {
        var otherMember = Member.Create(_member.GroupId, "Other Player", CreatedAt);

        Assert.Equal(-2000, BalanceOf(Charge(2000), LedgerEntry.Payment(otherMember, 2000, CreatedAt)));
    }

    [Fact]
    public void Balance_Overflow_Throws()
    {
        Assert.Throws<OverflowException>(() => BalanceOf(Payment(long.MaxValue), Payment(1)));
    }

    [Fact]
    public void Reverse_WrongPayment_RestoresBalanceAndKeepsOriginal()
    {
        var charge = Charge(2000);
        var payment = Payment(2000);

        var reversal = payment.Reverse(CreatedAt.AddDays(1));

        Assert.Equal(-2000, BalanceOf(charge, payment, reversal));
        Assert.Equal(2000, payment.AmountKopecks);
        Assert.Equal(payment.Id, reversal.ReversedEntryId);
    }

    [Fact]
    public void Reverse_Reversal_Throws()
    {
        var reversal = Payment(2000).Reverse(CreatedAt);

        Assert.Throws<InvalidOperationException>(() => reversal.Reverse(CreatedAt));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_NotPositiveAmount_Throws(long kopecks)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Charge(kopecks));
        Assert.Throws<ArgumentOutOfRangeException>(() => Payment(kopecks));
    }

    [Fact]
    public void DomainAssembly_Properties_DoNotUseFractionalNumbers()
    {
        Type[] fractionalTypes = [typeof(decimal), typeof(double), typeof(float)];

        var fractionalProperties = typeof(LedgerEntry).Assembly.GetTypes()
            .SelectMany(type => type.GetProperties())
            .Where(property => fractionalTypes.Contains(
                Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType));

        Assert.Empty(fractionalProperties);
    }

    private LedgerEntry Charge(long kopecks) => LedgerEntry.Charge(_member, kopecks, CreatedAt);

    private LedgerEntry Payment(long kopecks) => LedgerEntry.Payment(_member, kopecks, CreatedAt);

    private long BalanceOf(params LedgerEntry[] entries) => MemberBalance.CalculateKopecks(_member.Id, entries);
}
