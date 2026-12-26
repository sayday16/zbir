namespace Zbir.Infrastructure.Messaging;

public readonly record struct DueMessage(Guid Id, DateTimeOffset NextAttemptAt);
