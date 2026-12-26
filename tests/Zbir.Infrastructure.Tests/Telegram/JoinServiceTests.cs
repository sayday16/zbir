using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Exceptions;
using Zbir.Domain.Groups;

namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class JoinServiceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly TelegramScenario _scenario = new(postgres);
    private readonly long _playerId = TelegramScenario.NewTelegramId();

    [Fact]
    public async Task Join_ApprovedByOrganizer_CreatesMemberOnce()
    {
        await _scenario.ConnectAsync();
        await _scenario.JoinAsync(_playerId, "Андрій Тестовий");
        Assert.Null(await _scenario.FindMemberAsync(_playerId));

        await _scenario.PressAsync(_scenario.OrganizerId, "Так");
        await _scenario.PressAsync(_scenario.OrganizerId, "Так");

        Assert.Equal("Андрій Тестовий", (await _scenario.FindMemberAsync(_playerId))?.DisplayName);
        Assert.Equal(1, await CountMembersAsync());
    }

    [Fact]
    public async Task Join_NotOrganizerPressesYes_ChangesNothing()
    {
        await _scenario.ConnectAsync();
        await _scenario.JoinAsync(_playerId, "Андрій Тестовий");

        await _scenario.PressAsync(_playerId, "Так");

        Assert.Null(await _scenario.FindMemberAsync(_playerId));
    }

    [Fact]
    public async Task Join_Rejected_CanTryAgain()
    {
        await _scenario.ConnectAsync();
        await _scenario.JoinAsync(_playerId, "Чуже Прізвище");
        await _scenario.PressAsync(_scenario.OrganizerId, "Ні");
        Assert.Null(await _scenario.FindMemberAsync(_playerId));

        await _scenario.JoinAsync(_playerId, "Андрій Тестовий");
        await _scenario.PressAsync(_scenario.OrganizerId, "Так");

        Assert.Equal("Андрій Тестовий", (await _scenario.FindMemberAsync(_playerId))?.DisplayName);
    }

    [Fact]
    public async Task Join_MemberAlreadyInList_LinksSamePerson()
    {
        await _scenario.ConnectAsync();
        var member = Member.Create(_scenario.Group.Id, "Testovyi Andrii", _scenario.Time.GetUtcNow());
        await _scenario.SaveAsync(member);

        await _scenario.JoinAsync(_playerId, "Андрій Тестовий");
        await _scenario.PressAsync(_scenario.OrganizerId, "Так");

        Assert.Equal(member.Id, (await _scenario.FindMemberAsync(_playerId))?.Id);
        Assert.Equal(1, await CountMembersAsync());
    }

    [Fact]
    public async Task Join_Organizer_NeedsNoApproval()
    {
        await _scenario.ConnectAsync();

        await _scenario.JoinAsync(_scenario.OrganizerId, "Організатор Тестовий");

        Assert.NotNull(await _scenario.FindMemberAsync(_scenario.OrganizerId));
    }

    [Fact]
    public async Task Join_OneWordName_AsksAgain()
    {
        await _scenario.ConnectAsync();

        await _scenario.EnterNameAsync(_playerId, "🔥");
        await _scenario.WriteAsync(_playerId, "Андрій Тестовий");
        await _scenario.PressAsync(_playerId, "Так, правильно");
        await _scenario.PressAsync(_scenario.OrganizerId, "Так");

        Assert.NotNull(await _scenario.FindMemberAsync(_playerId));
    }

    [Fact]
    public async Task Join_OrganizerCannotBeReached_KeepsRequestInList()
    {
        await _scenario.ConnectAsync();
        await _scenario.EnterNameAsync(_playerId, "Андрій Тестовий");
        _scenario.Bot.MessageFailure = new ApiRequestException("Forbidden", 403);
        await _scenario.PressAsync(_playerId, "Так, правильно");
        _scenario.Bot.MessageFailure = null;

        await _scenario.WriteAsync(_scenario.OrganizerId, "/requests");
        await _scenario.PressAsync(_scenario.OrganizerId, "Так");

        Assert.NotNull(await _scenario.FindMemberAsync(_playerId));
    }

    [Fact]
    public async Task Join_NameNotConfirmed_IsNotShownToOrganizer()
    {
        await _scenario.ConnectAsync();

        await _scenario.EnterNameAsync(_playerId, "Андрій Тестовий");
        await _scenario.WriteAsync(_scenario.OrganizerId, "/requests");

        Assert.Equal(
            "Тебе звати Андрій Тестовий, правильно?",
            _scenario.Bot.LastMessageTo(_playerId).Text);
        Assert.Equal("Нових заявок немає.", _scenario.Bot.LastMessageTo(_scenario.OrganizerId).Text);
    }

    [Fact]
    public async Task Join_NameChanged_SavesOnlyConfirmedName()
    {
        await _scenario.ConnectAsync();
        await _scenario.EnterNameAsync(_playerId, "Андрій Тествий");
        var oldButton = _scenario.FindButton("Так, правильно");
        await _scenario.PressAsync(_playerId, "Ні, змінити");
        await _scenario.WriteAsync(_playerId, "Андрій Тестовий");

        await _scenario.PressAsync(_playerId, oldButton);
        Assert.Equal(0, await CountSubmittedAsync());

        await _scenario.PressAsync(_playerId, "Так, правильно");
        await _scenario.PressAsync(_scenario.OrganizerId, "Так");

        Assert.Equal("Андрій Тестовий", (await _scenario.FindMemberAsync(_playerId))?.DisplayName);
    }

    [Fact]
    public async Task Join_AnotherUserPressesNameButton_ChangesNothing()
    {
        await _scenario.ConnectAsync();
        await _scenario.EnterNameAsync(_playerId, "Андрій Тестовий");

        await _scenario.PressAsync(TelegramScenario.NewTelegramId(), "Так, правильно");

        Assert.Equal(0, await CountSubmittedAsync());
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _scenario.DisposeAsync().AsTask();

    private Task<int> CountSubmittedAsync() => _scenario.QueryAsync(
        dbContext => dbContext.JoinRequests.CountAsync(request => request.GroupId == _scenario.Group.Id
            && request.FullName != null
            && request.NameConfirmationId == null));

    private Task<int> CountMembersAsync() => _scenario.QueryAsync(
        dbContext => dbContext.Members.CountAsync(member => member.GroupId == _scenario.Group.Id));
}
