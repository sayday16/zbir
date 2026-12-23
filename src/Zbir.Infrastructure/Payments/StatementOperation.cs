namespace Zbir.Infrastructure.Payments;

public sealed record StatementOperation(
    string Id,
    DateTimeOffset OccurredAt,
    long AmountKopecks,
    int CurrencyCode,
    string? Description,
    string? Comment,
    bool IsOnHold);
