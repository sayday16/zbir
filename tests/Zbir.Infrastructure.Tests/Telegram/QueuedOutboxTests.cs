namespace Zbir.Infrastructure.Tests.Telegram;

[Collection(RabbitMqCollection.Name)]
public sealed class QueuedOutboxTests(PostgresFixture postgres, RabbitMqFixture rabbitMq)
    : OutboxTests(postgres, rabbitMq);
