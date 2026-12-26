using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class TelegramUpdateReaderTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly TelegramScenario _scenario = new(postgres);

    [Fact]
    public async Task ReadAsync_BrokenUpdate_IsSkippedAndNextIsHandled()
    {
        var userId = TelegramScenario.NewTelegramId();
        _scenario.Bot.Updates.Enqueue(
        [
            new Update { Id = 7, Message = new Message { Text = "/connect code" } },
            new Update
            {
                Id = 8,
                Message = new Message
                {
                    Chat = new Chat { Id = userId, Type = ChatType.Private },
                    From = TelegramScenario.CreateUser(userId),
                    Text = "/balance"
                }
            }
        ]);
        var reader = _scenario.Services.GetRequiredService<TelegramUpdateReader>();

        await reader.ReadAsync(CancellationToken.None);
        await reader.ReadAsync(CancellationToken.None);

        Assert.Single(_scenario.Bot.Messages);
        Assert.Equal([null, 9], _scenario.Bot.UpdateRequests.Select(request => request.Offset));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _scenario.DisposeAsync().AsTask();
}
