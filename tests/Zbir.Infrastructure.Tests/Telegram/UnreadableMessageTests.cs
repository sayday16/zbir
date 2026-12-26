using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class UnreadableMessageTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly TelegramScenario _scenario = new(postgres);
    private readonly long _playerId = TelegramScenario.NewTelegramId();

    public static TheoryData<string> Kinds => ["sticker", "photo", "voice"];

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task Handle_UnreadableMessage_ShowsHelp(string kind)
    {
        await _scenario.SendAsync(_playerId, CreateContent(kind));

        Assert.Contains("/balance", _scenario.Bot.LastMessageTo(_playerId).Text);
    }

    [Fact]
    public async Task Handle_StickerInsteadOfName_AsksForName()
    {
        await _scenario.ConnectAsync();
        await _scenario.WriteAsync(_playerId, $"/start join_{_scenario.Group.Id:N}");

        await _scenario.SendAsync(_playerId, CreateContent("sticker"));

        Assert.Contains("ім'я та прізвище", _scenario.Bot.LastMessageTo(_playerId).Text);
    }

    [Fact]
    public async Task Handle_StickerInGroup_IsIgnored()
    {
        var message = CreateContent("sticker");
        message.Chat = new Chat { Id = _scenario.ChatId, Type = ChatType.Supergroup };
        message.From = TelegramScenario.CreateUser(_playerId);

        await _scenario.HandleAsync(new Update { Message = message });

        Assert.Empty(_scenario.Bot.Messages);
    }

    [Fact]
    public async Task Handle_ServiceMessage_IsIgnored()
    {
        await _scenario.SendAsync(_playerId, new Message { PinnedMessage = new Message() });

        Assert.Empty(_scenario.Bot.Messages);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _scenario.DisposeAsync().AsTask();

    private static Message CreateContent(string kind) => kind switch
    {
        "sticker" => new Message { Sticker = new Sticker() },
        "photo" => new Message { Photo = [new PhotoSize()] },
        _ => new Message { Voice = new Voice() }
    };
}
