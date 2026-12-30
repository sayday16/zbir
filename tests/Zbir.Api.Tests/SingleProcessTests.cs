using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Outbox;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class SingleProcessTests(ApiFixture api) : IAsyncLifetime
{
    private const string Key = "wake-key";

    private readonly ApiScenario _scenario = new(api);
    private readonly long _userId = ApiScenario.NewTelegramId();

    public Task InitializeAsync() => _scenario.StartAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Start_SendsMessagesLeftBeforeSleep()
    {
        await AddMessageAsync();
        await using var site = CreateSite();
        using var client = site.CreateClient();

        await WaitForMessagesAsync(1);
    }

    [Fact]
    public async Task Wake_RunningApp_SendsNewMessage()
    {
        await AddMessageAsync();
        await using var site = CreateSite();
        using var client = site.CreateClient();
        await WaitForMessagesAsync(1);
        await AddMessageAsync();

        Assert.Equal(HttpStatusCode.OK, await WakeAsync(client, Key));
        await WaitForMessagesAsync(2);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    public async Task Wake_WithoutValidKey_IsRefused(string? key)
    {
        await using var site = CreateSite();
        using var client = site.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, await WakeAsync(client, key));
    }

    [Fact]
    public async Task Wake_SeparateWorker_DoesNotExist()
    {
        using var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, await WakeAsync(client, Key));
    }

    [Fact]
    public async Task Live_DatabaseIsUnavailable_StillAnswers()
    {
        await using var site = CreateSite("Host=127.0.0.1;Port=1;Database=zbir;Username=zbir;Password=test;Timeout=1");
        using var client = site.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/live")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public void Start_WithoutKey_IsRefused()
    {
        using var site = CreateSite(key: "");

        Assert.Throws<InvalidOperationException>(site.CreateClient);
    }

    private WebApplicationFactory<Program> CreateSite(string? connectionString = null, string key = Key) =>
        api.WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Zbir", connectionString ?? api.Postgres.ConnectionString)
            .UseSetting("Telegram:UseWebhook", "true")
            .UseSetting("MiniApp:Url", "https://zbir.test")
            .UseSetting("Wake:Key", key));

    private Task AddMessageAsync() => _scenario.SaveAsync(OutboxMessage.Create(
        _scenario.Group.Id,
        OutboxKind.JoinResult,
        _userId,
        "Test",
        ApiFixture.Now));

    private async Task WaitForMessagesAsync(int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        while (await CountSentAsync() < count)
        {
            await Task.Delay(50, timeout.Token);
        }

        Assert.Equal(count, api.Bot.TextsTo(_userId).Count);
    }

    private Task<int> CountSentAsync() => _scenario.QueryAsync(dbContext => dbContext.OutboxMessages.CountAsync(
        message => message.ChatId == _userId && message.Status == OutboxStatus.Sent));

    private static async Task<HttpStatusCode> WakeAsync(HttpClient client, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/wake");

        if (key is not null)
        {
            request.Headers.Add("X-Wake-Key", key);
        }

        using var response = await client.SendAsync(request);

        return response.StatusCode;
    }
}
