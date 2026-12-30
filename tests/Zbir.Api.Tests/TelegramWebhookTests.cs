using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class TelegramWebhookTests : IAsyncLifetime
{
    private const string SiteAddress = "https://zbir.test";

    private readonly ApiFixture _api;
    private readonly WebApplicationFactory<Program> _site;
    private readonly long _userId = ApiScenario.NewTelegramId();
    private readonly string _secret = new WebhookSecret(SignedInitData.BotToken).Value;

    public TelegramWebhookTests(ApiFixture api)
    {
        _api = api;
        _site = CreateSite();
    }

    [Fact]
    public async Task Update_WithSecret_IsAnswered()
    {
        Assert.Equal(HttpStatusCode.OK, await SendAsync(CreateUpdate(), _secret));
        Assert.Single(_api.Bot.TextsTo(_userId));
    }

    [Fact]
    public async Task SameUpdate_SentAgain_IsHandledOnce()
    {
        var update = CreateUpdate();

        await SendAsync(update, _secret);

        Assert.Equal(HttpStatusCode.OK, await SendAsync(update, _secret));
        Assert.Single(_api.Bot.TextsTo(_userId));
    }

    [Fact]
    public async Task SameUpdate_SentAtTheSameTime_IsHandledOnce()
    {
        var update = CreateUpdate();

        var statuses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendAsync(update, _secret)));

        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.OK, status));
        Assert.Single(_api.Bot.TextsTo(_userId));
    }

    [Fact]
    public async Task SameUpdate_AfterRestart_IsHandledOnce()
    {
        var update = CreateUpdate();
        await SendAsync(update, _secret);
        await using var restarted = CreateSite();

        Assert.Equal(HttpStatusCode.OK, await SendAsync(update, _secret, restarted));
        Assert.Single(_api.Bot.TextsTo(_userId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong")]
    public async Task Update_WithoutValidSecret_IsRefusedAndNotRemembered(string? secret)
    {
        var update = CreateUpdate();

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(update, secret));
        Assert.Empty(_api.Bot.TextsTo(_userId));

        await SendAsync(update, _secret);

        Assert.Single(_api.Bot.TextsTo(_userId));
    }

    [Fact]
    public async Task UnreadableUpdate_IsAcceptedSoThatNextOnesAreNotBlocked()
    {
        Assert.Equal(HttpStatusCode.OK, await SendAsync("{", _secret));
    }

    [Fact]
    public async Task BrokenUpdate_IsAcceptedAndRemembered()
    {
        var updateId = NewUpdateId();
        var update = Serialize(new Update { Id = updateId, Message = new Message { Text = "/connect code" } });

        Assert.Equal(HttpStatusCode.OK, await SendAsync(update, _secret));

        await using var dbContext = _api.Postgres.CreateContext();
        Assert.True(await dbContext.HandledUpdates.AnyAsync(handled => handled.Id == updateId));
    }

    [Fact]
    public async Task Update_InterruptedByDatabase_IsHandledWhenSentAgain()
    {
        var update = CreateUpdate();
        _api.Bot.MessageFailures[_userId] = new NpgsqlException("Test", new IOException());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, await SendAsync(update, _secret));

        _api.Bot.MessageFailures.Remove(_userId);
        var textsBefore = _api.Bot.TextsTo(_userId).Count;

        Assert.Equal(HttpStatusCode.OK, await SendAsync(update, _secret));
        Assert.Equal(textsBefore + 1, _api.Bot.TextsTo(_userId).Count);
    }

    [Fact]
    public async Task OldUpdates_AreForgotten()
    {
        var oldId = NewUpdateId();
        var recentId = NewUpdateId();
        await using var dbContext = _api.Postgres.CreateContext();
        dbContext.AddRange(
            new HandledUpdate
            {
                Id = oldId,
                HandledAt = ApiFixture.Now - TelegramUpdateReceiver.RememberedFor - TimeSpan.FromMinutes(1)
            },
            new HandledUpdate { Id = recentId, HandledAt = ApiFixture.Now - TimeSpan.FromDays(1) });
        await dbContext.SaveChangesAsync();

        await SendAsync(CreateUpdate(), _secret);

        Assert.False(await dbContext.HandledUpdates.AnyAsync(handled => handled.Id == oldId));
        Assert.True(await dbContext.HandledUpdates.AnyAsync(handled => handled.Id == recentId));
    }

    [Fact]
    public async Task Start_SetsWebhookWithSecret()
    {
        using var client = _site.CreateClient();
        await WaitUntilAsync(() => _api.Bot.Webhooks.Count > 0);

        var webhook = _api.Bot.Webhooks[^1];

        Assert.Equal($"{SiteAddress}/telegram/updates", webhook.Url);
        Assert.Equal(_secret, webhook.SecretToken);
        Assert.Equal(1, webhook.MaxConnections);
        Assert.Equal(
            [UpdateType.Message, UpdateType.CallbackQuery, UpdateType.PollAnswer],
            webhook.AllowedUpdates);
    }

    [Fact]
    public async Task Webhook_TurnedOff_DoesNotExist()
    {
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(CreateUpdate(), _secret, _api));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _site.DisposeAsync();

    private WebApplicationFactory<Program> CreateSite() => _api.WithWebHostBuilder(builder => builder
        .UseSetting("Telegram:UseWebhook", "true")
        .UseSetting("Wake:Key", "test")
        .UseSetting("MiniApp:Url", SiteAddress));

    private string CreateUpdate() => Serialize(new Update
    {
        Id = NewUpdateId(),
        Message = new Message
        {
            Chat = new Chat { Id = _userId, Type = ChatType.Private },
            From = new User { Id = _userId, FirstName = "Test" },
            Text = "/balance"
        }
    });

    private async Task<HttpStatusCode> SendAsync(
        string update,
        string? secret,
        WebApplicationFactory<Program>? site = null)
    {
        using var client = (site ?? _site).CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, BotSetup.WebhookPath)
        {
            Content = new StringContent(update, Encoding.UTF8, "application/json")
        };

        if (secret is not null)
        {
            request.Headers.Add(WebhookSecret.HeaderName, secret);
        }

        using var response = await client.SendAsync(request);

        return response.StatusCode;
    }

    private static string Serialize(Update update) => JsonSerializer.Serialize(update, JsonBotAPI.Options);

    private static int NewUpdateId() => Random.Shared.Next(1, int.MaxValue);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        while (!condition())
        {
            await Task.Delay(20, timeout.Token);
        }
    }
}
