using System.Net;
using Telegram.Bot.Exceptions;
using Zbir.Domain.Groups;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class ChatSummaryTests(ApiFixture api) : IAsyncLifetime
{
    private readonly ApiScenario _scenario = new(api);

    private string Path => $"/api/groups/{_scenario.Group.Id}/chat";

    public Task InitializeAsync()
    {
        api.Bot.ChatFailure = null;
        api.Bot.ChatPeople = 4;

        return _scenario.StartAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Organizer_SeesPeopleWithoutBotAndJoinedMembers()
    {
        await _scenario.AddPlayersAsync(1);
        await _scenario.SaveAsync(Member.Create(_scenario.Group.Id, "Without Telegram", ApiFixture.Now));

        Assert.Equal(new ChatSummary(3, 2), await GetAsync());
    }

    [Fact]
    public async Task TelegramFailure_LeavesCountUnknown()
    {
        api.Bot.ChatFailure = new RequestException("No connection");

        Assert.Equal(new ChatSummary(null, 1), await GetAsync());
    }

    [Fact]
    public async Task Player_IsForbidden()
    {
        var player = (await _scenario.AddPlayersAsync(1))[0];

        await _scenario.AssertErrorAsync(
            HttpStatusCode.Forbidden,
            GameErrors.OrganizerOnly,
            player,
            HttpMethod.Get,
            Path);
    }

    [Fact]
    public async Task ForeignGroup_LooksLikeMissing()
    {
        var foreign = new ApiScenario(api);
        await foreign.StartAsync();

        await _scenario.AssertErrorAsync(
            HttpStatusCode.NotFound,
            GameErrors.NotFound,
            foreign.Organizer,
            HttpMethod.Get,
            Path);
    }

    private Task<ChatSummary> GetAsync() =>
        _scenario.SendAsync<ChatSummary>(_scenario.Organizer, HttpMethod.Get, Path);
}
