namespace Zbir.Infrastructure.Monobank;

public sealed record MonobankJar(string Id, string Title, int CurrencyCode, long Balance, string? PaymentUrl = null);
