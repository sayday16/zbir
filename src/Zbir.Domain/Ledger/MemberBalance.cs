namespace Zbir.Domain.Ledger;

public static class MemberBalance
{
    public static long CalculateKopecks(Guid memberId, IEnumerable<LedgerEntry> entries) =>
        entries.Where(entry => entry.MemberId == memberId).Sum(entry => entry.AmountKopecks);
}
