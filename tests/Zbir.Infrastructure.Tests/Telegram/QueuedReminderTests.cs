namespace Zbir.Infrastructure.Tests.Telegram;

[Collection(RabbitMqCollection.Name)]
public sealed class QueuedReminderTests(PostgresFixture postgres, RabbitMqFixture rabbitMq)
    : ReminderTests(postgres, rabbitMq);
