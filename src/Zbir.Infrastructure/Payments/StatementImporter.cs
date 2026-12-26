using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Groups;
using Zbir.Domain.Outbox;
using Zbir.Domain.Payments;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Payments;

public sealed class StatementImporter(
    ZbirDbContext dbContext,
    IStatementSource source,
    TimeProvider timeProvider)
{
    public async Task<ImportResult> ImportAsync(Guid groupId, CancellationToken cancellationToken = default)
    {
        var plannedConnection = await dbContext.JarConnections.AsNoTracking()
            .SingleOrDefaultAsync(connection => connection.GroupId == groupId, cancellationToken)
            ?? throw new PaymentException("Jar is not connected to this group.");
        var importedAt = timeProvider.GetUtcNow();

        if (plannedConnection.CountsFrom > importedAt)
        {
            throw new PaymentException("Payments are counted from a later date.");
        }

        var operations = await ReadOperationsAsync(plannedConnection, importedAt, cancellationToken);
        var settled = operations.Where(operation => !operation.IsOnHold).ToArray();
        var onHold = operations.Where(operation => operation.IsOnHold).ToArray();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var group = await dbContext.LockGroupAsync(groupId, cancellationToken);
        var connection = await dbContext.JarConnections
            .SingleAsync(connection => connection.GroupId == groupId, cancellationToken);
        var added = await AddNewAsync(group, settled, importedAt, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        var (credited, pending) = await CreditMatchedAsync(
            group,
            connection,
            [.. added.Select(operation => operation.Id)],
            importedAt,
            cancellationToken);
        connection.CompleteImport(
            onHold.Select(operation => operation.OccurredAt).Append(importedAt).Min(),
            importedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ImportResult(
            added.Count,
            credited,
            pending,
            added.Count(operation => operation.Status == BankTransactionStatus.Ignored),
            onHold.Length);
    }

    private async Task<List<StatementOperation>> ReadOperationsAsync(
        JarConnection connection,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var operations = new List<StatementOperation>();

        await foreach (var operation in source.ReadAsync(
            connection.JarId,
            connection.GetImportStart(),
            to,
            cancellationToken))
        {
            if (operation.OccurredAt >= connection.CountsFrom)
            {
                operations.Add(operation);
            }
        }

        return operations;
    }

    private async Task<IReadOnlyList<BankTransaction>> AddNewAsync(
        Group group,
        IReadOnlyCollection<StatementOperation> operations,
        DateTimeOffset importedAt,
        CancellationToken cancellationToken)
    {
        var externalIds = operations.Select(operation => operation.Id).ToArray();
        var knownIds = await dbContext.BankTransactions
            .Where(transaction => externalIds.Contains(transaction.ExternalId))
            .Select(transaction => transaction.ExternalId)
            .ToListAsync(cancellationToken);
        BankTransaction[] added =
        [
            .. operations
                .DistinctBy(operation => operation.Id)
                .ExceptBy(knownIds, operation => operation.Id)
                .Select(operation => BankTransaction.Import(
                    group.Id,
                    operation.Id,
                    operation.OccurredAt,
                    operation.AmountKopecks,
                    operation.CurrencyCode,
                    operation.Description,
                    operation.Comment,
                    importedAt))
        ];
        dbContext.BankTransactions.AddRange(added);

        return added;
    }

    private async Task<(int Credited, int Pending)> CreditMatchedAsync(
        Group group,
        JarConnection connection,
        HashSet<Guid> addedIds,
        DateTimeOffset creditedAt,
        CancellationToken cancellationToken)
    {
        var members = await dbContext.Members
            .Where(member => member.GroupId == group.Id)
            .ToDictionaryAsync(member => member.Id, cancellationToken);
        var aliases = await dbContext.PayerAliases
            .Where(alias => alias.GroupId == group.Id)
            .ToListAsync(cancellationToken);
        var pending = await dbContext.BankTransactions
            .Where(transaction => transaction.GroupId == group.Id
                && transaction.Status == BankTransactionStatus.Pending)
            .OrderBy(transaction => transaction.OccurredAt)
            .ToListAsync(cancellationToken);
        var matcher = new PayerMatcher(members.Values, aliases, connection.OwnerId, group.CreditsFullNameMatch);
        var credited = 0;

        foreach (var transaction in pending)
        {
            var match = matcher.Match(PayerSignature.Normalize(transaction.Description));

            if (match.MemberId is { } memberId)
            {
                var share = new PaymentShare(members[memberId], transaction.AmountKopecks);
                dbContext.LedgerEntries.AddRange(transaction.Credit([share], [], creditedAt));
                credited++;
            }
            else if (addedIds.Contains(transaction.Id) && group.OrganizerTelegramId is { } organizerId)
            {
                var card = PaymentCard.Create(new PaymentReview(
                    group,
                    transaction,
                    [.. members.Values],
                    [.. match.SuggestedMemberIds.Select(id => members[id])],
                    History: [],
                    IsPayerRemembered: false));
                dbContext.OutboxMessages.Add(OutboxMessage.Create(
                    group.Id,
                    OutboxKind.PaymentReview,
                    organizerId,
                    card.Text,
                    creditedAt,
                    buttons: [.. card.Buttons]));
            }
        }

        return (credited, pending.Count - credited);
    }
}
