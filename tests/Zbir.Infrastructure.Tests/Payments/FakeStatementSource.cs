using System.Runtime.CompilerServices;
using Zbir.Domain.Payments;
using Zbir.Infrastructure.Payments;

namespace Zbir.Infrastructure.Tests.Payments;

internal sealed class FakeStatementSource : IStatementSource
{
    private readonly List<StatementOperation> _operations = [];

    public Exception? Failure { get; set; }

    public DateTimeOffset? RequestedFrom { get; private set; }

    public string Add(
        string? description,
        long amountKopecks = 2000,
        DateTimeOffset? occurredAt = null,
        bool isOnHold = false,
        string? comment = null)
    {
        var id = Guid.NewGuid().ToString();
        _operations.Add(new StatementOperation(
            id,
            occurredAt ?? PaymentScenario.StartedAt.AddHours(1),
            amountKopecks,
            BankTransaction.HryvniaCode,
            description,
            comment,
            isOnHold));

        return id;
    }

    public void Settle(string id)
    {
        var index = _operations.FindIndex(operation => operation.Id == id);
        _operations[index] = _operations[index] with { IsOnHold = false };
    }

    public async IAsyncEnumerable<StatementOperation> ReadAsync(
        string accountId,
        DateTimeOffset from,
        DateTimeOffset to,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        RequestedFrom = from;

        foreach (var operation in _operations.Where(operation => operation.OccurredAt >= from))
        {
            await Task.Yield();
            yield return operation;
        }

        if (Failure is not null)
        {
            throw Failure;
        }
    }
}
