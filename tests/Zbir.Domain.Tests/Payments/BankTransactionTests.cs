using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;
using Zbir.Domain.Payments;

namespace Zbir.Domain.Tests.Payments;

public class BankTransactionTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 15, 18, 0, 0, TimeSpan.Zero);

    private readonly Member _first;
    private readonly Member _second;

    public BankTransactionTests()
    {
        _first = Member.Create(Guid.NewGuid(), "First Player", CreatedAt);
        _second = Member.Create(_first.GroupId, "Second Player", CreatedAt);
    }

    [Theory]
    [InlineData(4000, 980, BankTransactionStatus.Pending)]
    [InlineData(-4000, 980, BankTransactionStatus.Ignored)]
    [InlineData(0, 980, BankTransactionStatus.Ignored)]
    [InlineData(4000, 840, BankTransactionStatus.Ignored)]
    public void Import_Operation_WaitsOnlyIfItIsHryvniaTopUp(long amount, int currency, BankTransactionStatus status)
    {
        Assert.Equal(status, Import(amount, currency).Status);
    }

    [Fact]
    public void Credit_TwoMembers_SplitsWholePayment()
    {
        var transaction = Import(4000);

        var entries = transaction.Credit([new(_first, 1500), new(_second, 2500)], [], CreatedAt);

        Assert.Equal(1500, MemberBalance.CalculateKopecks(_first.Id, entries));
        Assert.Equal(2500, MemberBalance.CalculateKopecks(_second.Id, entries));
        Assert.All(entries, entry => Assert.Equal(transaction.Id, entry.BankTransactionId));
        Assert.Equal(BankTransactionStatus.Credited, transaction.Status);
    }

    [Fact]
    public void Credit_SameSharesAgain_AddsNothing()
    {
        var transaction = Import(4000);
        var history = transaction.Credit([new(_first, 4000)], [], CreatedAt);

        Assert.Empty(transaction.Credit([new(_first, 4000)], history, CreatedAt));
    }

    [Fact]
    public void Credit_AnotherMember_MovesPaymentThroughReversal()
    {
        var transaction = Import(4000);
        var history = transaction.Credit([new(_first, 4000)], [], CreatedAt).ToList();

        history.AddRange(transaction.Credit([new(_second, 4000)], history, CreatedAt));
        history.AddRange(transaction.Credit([new(_first, 4000)], history, CreatedAt));

        Assert.Equal(5, history.Count);
        Assert.Equal(4000, MemberBalance.CalculateKopecks(_first.Id, history));
        Assert.Equal(0, MemberBalance.CalculateKopecks(_second.Id, history));
    }

    [Fact]
    public void Ignore_CreditedPayment_ReversesIt()
    {
        var transaction = Import(4000);
        var history = transaction.Credit([new(_first, 4000)], [], CreatedAt).ToList();

        history.AddRange(transaction.Ignore(history, CreatedAt));

        Assert.Equal(0, MemberBalance.CalculateKopecks(_first.Id, history));
        Assert.Equal(BankTransactionStatus.Ignored, transaction.Status);
    }

    [Fact]
    public void Credit_WrongShares_Throws()
    {
        var transaction = Import(4000);
        var stranger = Member.Create(Guid.NewGuid(), "Stranger", CreatedAt);
        PaymentShare[][] wrongShares =
        [
            [],
            [new(_first, 3999)],
            [new(_first, 4001)],
            [new(_first, 5000), new(_second, -1000)],
            [new(_first, 2000), new(_first, 2000)],
            [new(stranger, 4000)]
        ];

        Assert.All(wrongShares, shares => Assert.Throws<ArgumentException>(() => transaction.Credit(shares, [], CreatedAt)));
        Assert.Equal(BankTransactionStatus.Pending, transaction.Status);
    }

    [Fact]
    public void Credit_Withdrawal_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Import(-4000).Credit([new(_first, -4000)], [], CreatedAt));
    }

    [Fact]
    public void Credit_HistoryOfAnotherTransaction_Throws()
    {
        var history = Import(4000).Credit([new(_first, 4000)], [], CreatedAt);

        Assert.Throws<ArgumentException>(() => Import(4000).Credit([new(_first, 4000)], history, CreatedAt));
    }

    private BankTransaction Import(long amountKopecks, int currencyCode = BankTransaction.HryvniaCode) =>
        BankTransaction.Import(
            _first.GroupId,
            Guid.NewGuid().ToString(),
            CreatedAt,
            amountKopecks,
            currencyCode,
            "Від: First Player",
            comment: null,
            CreatedAt);
}
