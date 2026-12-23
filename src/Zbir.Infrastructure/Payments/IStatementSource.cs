namespace Zbir.Infrastructure.Payments;

public interface IStatementSource
{
    IAsyncEnumerable<StatementOperation> ReadAsync(
        string accountId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);
}
