using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Infrastructure.Games;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Api.Tests;

internal sealed class ApiScenario(ApiFixture api)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public Group Group { get; } = Group.Create("Thursday Futsal", ApiFixture.Now);

    public Member Organizer { get; private set; } = null!;

    public async Task StartAsync()
    {
        Organizer = CreateMember("Organizer");
        Group.IssueConnectionCode($"{Guid.NewGuid()}", ApiFixture.Now);
        Group.TryConnectChat(Group.ConnectionCode!, -NewTelegramId(), Organizer.TelegramUserId!.Value, ApiFixture.Now);
        await SaveAsync(Group, Organizer);
    }

    public async Task<Game> AddGameAsync(DateTimeOffset? startsAt = null)
    {
        var game = Game.Create(Group.Id, startsAt ?? ApiFixture.Now, ApiFixture.Now);
        await SaveAsync(game);

        return game;
    }

    public async Task<Member[]> AddPlayersAsync(int count)
    {
        Member[] players = [.. Enumerable.Range(1, count).Select(number => CreateMember($"Player {number}"))];
        await SaveAsync(players);

        return players;
    }

    public Task<GameState> SendAsync(Member member, HttpMethod method, string path, object? body = null) =>
        SendAsync<GameState>(member, method, path, body);

    public async Task<T> SendAsync<T>(Member member, HttpMethod method, string path, object? body = null)
    {
        using var response = await SendRawAsync(member, method, path, body);

        return response.IsSuccessStatusCode
            ? (await response.Content.ReadFromJsonAsync<T>(JsonOptions))!
            : throw new InvalidOperationException(
                $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    public async Task<HttpResponseMessage> SendRawAsync(
        Member member,
        HttpMethod method,
        string path,
        object? body = null)
    {
        using var client = ClientOf(member);
        using var request = new HttpRequestMessage(method, path)
        {
            Content = body is null ? null : JsonContent.Create(body)
        };

        return await client.SendAsync(request);
    }

    public async Task AssertErrorAsync(
        HttpStatusCode status,
        string code,
        Member member,
        HttpMethod method,
        string path,
        object? body = null)
    {
        using var response = await SendRawAsync(member, method, path, body);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, problem.GetProperty("code").GetString());
    }

    public async Task<T> QueryAsync<T>(Func<ZbirDbContext, Task<T>> query)
    {
        await using var dbContext = api.Postgres.CreateContext();

        return await query(dbContext);
    }

    public Member CreateMember(string name)
    {
        var member = Member.Create(Group.Id, name, ApiFixture.Now);
        member.LinkTelegram(NewTelegramId());

        return member;
    }

    public HttpClient ClientOf(Member member) => ClientOf(member.TelegramUserId!.Value);

    public HttpClient ClientOf(long telegramUserId)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "tma",
            SignedInitData.Create(telegramUserId, ApiFixture.Now));

        return client;
    }

    public async Task SaveAsync(params IEnumerable<object> entities)
    {
        await using var dbContext = api.Postgres.CreateContext();
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync();
    }

    public static long NewTelegramId() => Random.Shared.NextInt64(1, 1L << 50);
}
