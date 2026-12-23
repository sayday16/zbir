namespace Zbir.Domain.Ledger;

public static class LedgerHistory
{
    public static IEnumerable<LedgerEntry> GetActive(IReadOnlyCollection<LedgerEntry> entries)
    {
        var reversedIds = entries.Select(entry => entry.ReversedEntryId).OfType<Guid>().ToHashSet();

        return entries.Where(entry => entry.Kind != LedgerEntryKind.Reversal && !reversedIds.Contains(entry.Id));
    }
}
