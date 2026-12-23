using System.Runtime.CompilerServices;
using Zbir.Infrastructure.Payments;

namespace Zbir.Infrastructure.Monobank;

public sealed class MonobankStatementSource(MonobankClient client) : IStatementSource
{
    public async IAsyncEnumerable<StatementOperation> ReadAsync(
        string accountId,
        DateTimeOffset from,
        DateTimeOffset to,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var transaction in client.GetJarStatementAsync(accountId, from, to, cancellationToken))
        {
            yield return new StatementOperation(
                transaction.Id,
                transaction.Time,
                transaction.Amount,
                transaction.CurrencyCode,
                transaction.Description,
                transaction.Comment,
                transaction.Hold);
        }
    }
}
