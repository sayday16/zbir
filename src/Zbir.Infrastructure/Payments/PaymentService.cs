using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Ledger;
using Zbir.Domain.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Payments;

public sealed class PaymentService(ZbirDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<WaitingPayment>> GetWaitingAsync(
        Guid groupId,
        CancellationToken cancellationToken = default)
    {
        var group = await dbContext.Groups.AsNoTracking()
            .SingleOrDefaultAsync(group => group.Id == groupId, cancellationToken)
            ?? throw new PaymentException("Group is not found.");
        var ownerId = await dbContext.JarConnections
            .Where(connection => connection.GroupId == groupId)
            .Select(connection => (Guid?)connection.OwnerId)
            .SingleOrDefaultAsync(cancellationToken);
        var members = await dbContext.Members.AsNoTracking()
            .Where(member => member.GroupId == groupId)
            .ToDictionaryAsync(member => member.Id, cancellationToken);
        var aliases = await dbContext.PayerAliases.AsNoTracking()
            .Where(alias => alias.GroupId == groupId)
            .ToListAsync(cancellationToken);
        var waiting = await dbContext.BankTransactions.AsNoTracking()
            .Where(transaction => transaction.GroupId == groupId
                && transaction.Status == BankTransactionStatus.Pending)
            .OrderBy(transaction => transaction.OccurredAt)
            .ToListAsync(cancellationToken);
        var matcher = new PayerMatcher(members.Values, aliases, ownerId, group.CreditsFullNameMatch);

        return
        [
            .. waiting.Select(transaction => new WaitingPayment(
                transaction,
                [.. matcher.Match(PayerSignature.Normalize(transaction.Description))
                    .SuggestedMemberIds.Select(id => members[id])]))
        ];
    }

    public async Task<IReadOnlyList<MemberAccount>> GetAccountsAsync(
        Guid groupId,
        CancellationToken cancellationToken = default)
    {
        var members = await dbContext.Members.AsNoTracking()
            .Where(member => member.GroupId == groupId)
            .OrderBy(member => member.DisplayName)
            .ToListAsync(cancellationToken);
        var entries = await dbContext.LedgerEntries.AsNoTracking()
            .Where(entry => entry.GroupId == groupId)
            .ToListAsync(cancellationToken);
        var entriesByMember = entries.ToLookup(entry => entry.MemberId);

        return
        [
            .. members.Select(member => new MemberAccount(
                member,
                MemberBalance.CalculateKopecks(member.Id, entriesByMember[member.Id])))
        ];
    }

    public async Task AssignAsync(
        Guid transactionId,
        IReadOnlyCollection<RequestedShare> requestedShares,
        bool remembersPayer,
        CancellationToken cancellationToken = default)
    {
        await using var databaseTransaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var (transaction, history) = await LockTransactionAsync(transactionId, cancellationToken);
        var members = (await dbContext.GetMembersAsync(
                transaction.GroupId,
                [.. requestedShares.Select(share => share.MemberId)],
                cancellationToken))
            .ToDictionary(member => member.Id);
        PaymentShare[] shares =
        [
            .. requestedShares.Select(share => new PaymentShare(
                members[share.MemberId],
                share.Kopecks ?? GetWholeAmount(transaction, requestedShares)))
        ];
        var now = timeProvider.GetUtcNow();
        dbContext.LedgerEntries.AddRange(transaction.Credit(shares, history, now));
        await ForgetPayerAsync(transaction, cancellationToken);

        if (remembersPayer
            && shares is [var onlyShare]
            && PayerSignature.Normalize(transaction.Description) is { } signature
            && !PayerSignature.IsOwnerCard(signature))
        {
            dbContext.PayerAliases.Add(PayerAlias.Create(onlyShare.Member, signature, transaction.Id, now));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await databaseTransaction.CommitAsync(cancellationToken);
    }

    public async Task IgnoreAsync(Guid transactionId, CancellationToken cancellationToken = default)
    {
        await using var databaseTransaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var (transaction, history) = await LockTransactionAsync(transactionId, cancellationToken);
        dbContext.LedgerEntries.AddRange(transaction.Ignore(history, timeProvider.GetUtcNow()));
        await ForgetPayerAsync(transaction, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await databaseTransaction.CommitAsync(cancellationToken);
    }

    public async Task<Guid> AddCashAsync(
        Guid groupId,
        Guid memberId,
        long kopecks,
        CancellationToken cancellationToken = default)
    {
        var members = await dbContext.GetMembersAsync(groupId, [memberId], cancellationToken);
        var payment = LedgerEntry.Payment(members[0], kopecks, timeProvider.GetUtcNow());
        dbContext.LedgerEntries.Add(payment);
        await dbContext.SaveChangesAsync(cancellationToken);

        return payment.Id;
    }

    public async Task UndoCashAsync(Guid entryId, CancellationToken cancellationToken = default)
    {
        var payment = await dbContext.LedgerEntries
            .SingleOrDefaultAsync(
                entry => entry.Id == entryId
                    && entry.Kind == LedgerEntryKind.Payment
                    && entry.BankTransactionId == null,
                cancellationToken)
            ?? throw new PaymentException("Cash payment is not found.");

        await using var databaseTransaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.LockGroupAsync(payment.GroupId, cancellationToken);

        if (await dbContext.LedgerEntries.AnyAsync(entry => entry.ReversedEntryId == entryId, cancellationToken))
        {
            throw new PaymentException("Cash payment is already undone.");
        }

        dbContext.LedgerEntries.Add(payment.Reverse(timeProvider.GetUtcNow()));
        await dbContext.SaveChangesAsync(cancellationToken);
        await databaseTransaction.CommitAsync(cancellationToken);
    }

    private static long GetWholeAmount(
        BankTransaction transaction,
        IReadOnlyCollection<RequestedShare> requestedShares) =>
        requestedShares.Count == 1
            ? transaction.AmountKopecks
            : throw new PaymentException("Every member needs an amount when a payment is split.");

    private async Task<(BankTransaction Transaction, List<LedgerEntry> History)> LockTransactionAsync(
        Guid transactionId,
        CancellationToken cancellationToken)
    {
        var groupId = await dbContext.BankTransactions
            .Where(transaction => transaction.Id == transactionId)
            .Select(transaction => (Guid?)transaction.GroupId)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new PaymentException("Bank transaction is not found.");
        await dbContext.LockGroupAsync(groupId, cancellationToken);

        return (
            await dbContext.BankTransactions
                .SingleAsync(transaction => transaction.Id == transactionId, cancellationToken),
            await dbContext.LedgerEntries
                .Where(entry => entry.GroupId == groupId && entry.BankTransactionId == transactionId)
                .ToListAsync(cancellationToken));
    }

    private Task<int> ForgetPayerAsync(BankTransaction transaction, CancellationToken cancellationToken) =>
        dbContext.PayerAliases
            .Where(alias => alias.GroupId == transaction.GroupId && alias.BankTransactionId == transaction.Id)
            .ExecuteDeleteAsync(cancellationToken);
}
