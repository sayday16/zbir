namespace Zbir.Infrastructure.Monobank;

public sealed record MonobankTransaction(
    string Id,
    DateTimeOffset Time,
    long Amount,
    int CurrencyCode,
    string? Description,
    string? Comment,
    bool Hold);
