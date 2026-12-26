using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;
using Zbir.Domain.Payments;

namespace Zbir.Infrastructure.Payments;

public sealed record PaymentReview(
    Group Group,
    BankTransaction Transaction,
    IReadOnlyList<Member> Members,
    IReadOnlyList<Member> SuggestedMembers,
    IReadOnlyCollection<LedgerEntry> History,
    bool IsPayerRemembered)
{
    public string Version => GetVersion(Transaction, History);

    public bool IsPending => Transaction.Status == BankTransactionStatus.Pending;

    public bool CanRememberPayer =>
        PayerSignature.CanBeRemembered(PayerSignature.Normalize(Transaction.Description));

    public static string GetVersion(BankTransaction transaction, IReadOnlyCollection<LedgerEntry> history) =>
        $"{(int)transaction.Status}-{history.Count}";
}
