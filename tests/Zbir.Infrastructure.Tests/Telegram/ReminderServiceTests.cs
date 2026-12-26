namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class ReminderServiceTests(PostgresFixture postgres) : ReminderTests(postgres, rabbitMq: null);
