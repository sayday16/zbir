using Zbir.Domain.Ledger;

namespace Zbir.Domain.Payments;

public sealed class BankTransaction
{
    public const int HryvniaCode = 980;

    private BankTransaction(
        Guid id,
        Guid groupId,
        string externalId,
        DateTimeOffset occurredAt,
        long amountKopecks,
        int currencyCode,
        string? description,
        string? comment,
        BankTransactionStatus status,
        DateTimeOffset importedAt)
    {
        Id = id;
        GroupId = groupId;
        ExternalId = externalId;
        OccurredAt = occurredAt;
        AmountKopecks = amountKopecks;
        CurrencyCode = currencyCode;
        Description = description;
        Comment = comment;
        Status = status;
        ImportedAt = importedAt;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public string ExternalId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public long AmountKopecks { get; private set; }

    public int CurrencyCode { get; private set; }

    public string? Description { get; private set; }

    public string? Comment { get; private set; }

    public BankTransactionStatus Status { get; private set; }

    public DateTimeOffset ImportedAt { get; private set; }

    public static BankTransaction Import(
        Guid groupId,
        string externalId,
        DateTimeOffset occurredAt,
        long amountKopecks,
        int currencyCode,
        string? description,
        string? comment,
        DateTimeOffset importedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalId);

        return new BankTransaction(
            Guid.CreateVersion7(),
            groupId,
            externalId,
            occurredAt.ToUniversalTime(),
            amountKopecks,
            currencyCode,
            description,
            comment,
            IsTopUp(amountKopecks, currencyCode) ? BankTransactionStatus.Pending : BankTransactionStatus.Ignored,
            importedAt.ToUniversalTime());
    }

    public IReadOnlyList<LedgerEntry> Credit(
        IReadOnlyCollection<PaymentShare> shares,
        IReadOnlyCollection<LedgerEntry> history,
        DateTimeOffset createdAt)
    {
        EnsureValidShares(shares);

        var activePayments = GetActivePayments(history);
        Status = BankTransactionStatus.Credited;

        if (activePayments.Select(payment => (payment.MemberId, payment.AmountKopecks)).ToHashSet()
            .SetEquals(shares.Select(share => (share.Member.Id, share.Kopecks))))
        {
            return [];
        }

        return
        [
            .. activePayments.Select(payment => payment.Reverse(createdAt)),
            .. shares.Select(share => LedgerEntry.Payment(share.Member, share.Kopecks, createdAt, Id))
        ];
    }

    public IReadOnlyList<LedgerEntry> Ignore(IReadOnlyCollection<LedgerEntry> history, DateTimeOffset createdAt)
    {
        var activePayments = GetActivePayments(history);
        Status = BankTransactionStatus.Ignored;

        return [.. activePayments.Select(payment => payment.Reverse(createdAt))];
    }

    private static bool IsTopUp(long amountKopecks, int currencyCode) =>
        amountKopecks > 0 && currencyCode == HryvniaCode;

    private LedgerEntry[] GetActivePayments(IReadOnlyCollection<LedgerEntry> history)
    {
        if (history.Any(entry => entry.BankTransactionId != Id))
        {
            throw new ArgumentException("History belongs to another transaction.", nameof(history));
        }

        return [.. LedgerHistory.GetActive(history)];
    }

    private void EnsureValidShares(IReadOnlyCollection<PaymentShare> shares)
    {
        if (!IsTopUp(AmountKopecks, CurrencyCode))
        {
            throw new InvalidOperationException("Only a top-up in hryvnias can be credited.");
        }

        if (shares.Any(share => share.Member.GroupId != GroupId))
        {
            throw new ArgumentException("Member belongs to another group.", nameof(shares));
        }

        if (shares.DistinctBy(share => share.Member.Id).Count() != shares.Count)
        {
            throw new ArgumentException("Each member can have only one share.", nameof(shares));
        }

        if (shares.Any(share => share.Kopecks <= 0) || shares.Sum(share => share.Kopecks) != AmountKopecks)
        {
            throw new ArgumentException("Shares must be positive and add up to the whole payment.", nameof(shares));
        }
    }
}
