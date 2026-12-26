using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class GroupChatServiceTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly TelegramScenario _scenario = new(postgres);

    [Fact]
    public async Task Connect_ValidCode_SavesChatAndOrganizer()
    {
        await _scenario.ConnectAsync();

        var group = await LoadGroupAsync();
        Assert.Equal(_scenario.ChatId, group.TelegramChatId);
        Assert.Equal(_scenario.OrganizerId, group.OrganizerTelegramId);
        Assert.NotNull(_scenario.Bot.LastMessageTo(_scenario.ChatId).ReplyMarkup);
    }

    [Fact]
    public async Task Connect_UsedCode_DoesNotChangeOrganizer()
    {
        await _scenario.ConnectAsync();

        await _scenario.WriteToGroupAsync(TelegramScenario.NewTelegramId(), $"/connect {_scenario.Code}");

        Assert.Equal(_scenario.OrganizerId, (await LoadGroupAsync()).OrganizerTelegramId);
    }

    [Fact]
    public async Task Connect_AnonymousAdministrator_IsRejected()
    {
        _scenario.Group.IssueConnectionCode(_scenario.Code, _scenario.Time.GetUtcNow());
        await _scenario.SaveAsync(_scenario.Group);

        await _scenario.HandleAsync(new Update
        {
            Message = new Message
            {
                Chat = new Chat { Id = _scenario.ChatId, Type = ChatType.Supergroup },
                From = TelegramScenario.CreateUser(_scenario.OrganizerId),
                SenderChat = new Chat { Id = _scenario.ChatId, Type = ChatType.Supergroup },
                Text = $"/connect {_scenario.Code}"
            }
        });

        Assert.Null((await LoadGroupAsync()).TelegramChatId);
    }

    [Fact]
    public async Task Join_AnyoneInConnectedChat_SendsButton()
    {
        await _scenario.ConnectAsync();

        await _scenario.WriteToGroupAsync(TelegramScenario.NewTelegramId(), $"/join@{FakeBot.Username}");

        Assert.Equal(2, _scenario.Bot.Messages.Count(message => message.ChatId?.Identifier == _scenario.ChatId));
        Assert.EndsWith(
            $"?start=join_{_scenario.Group.Id:N}",
            _scenario.FindButton("Приєднатися").Url);
    }

    [Fact]
    public async Task Join_UnknownChat_SendsNoButton()
    {
        await _scenario.WriteToGroupAsync(_scenario.OrganizerId, "/join");

        Assert.Null(_scenario.Bot.LastMessageTo(_scenario.ChatId).ReplyMarkup);
    }

    [Fact]
    public async Task Migration_ToSupergroup_KeepsConnection()
    {
        await _scenario.ConnectAsync();
        var newChatId = -TelegramScenario.NewTelegramId();

        await _scenario.HandleAsync(new Update
        {
            Message = new Message
            {
                Chat = new Chat { Id = _scenario.ChatId, Type = ChatType.Group },
                MigrateToChatId = newChatId
            }
        });

        Assert.Equal(newChatId, (await LoadGroupAsync()).TelegramChatId);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _scenario.DisposeAsync().AsTask();

    private Task<Zbir.Domain.Groups.Group> LoadGroupAsync() =>
        _scenario.QueryAsync(dbContext => dbContext.Groups.SingleAsync(group => group.Id == _scenario.Group.Id));
}
