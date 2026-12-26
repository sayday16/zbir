namespace Zbir.Infrastructure.Monobank;

public sealed record MonobankWebhookEvent(string AccountId, long Amount);
