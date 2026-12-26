namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class OutboxSenderTests(PostgresFixture postgres) : OutboxTests(postgres, rabbitMq: null);
