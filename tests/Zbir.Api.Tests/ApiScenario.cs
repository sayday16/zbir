using System.Net.Http.Headers;
using Zbir.Domain.Groups;

namespace Zbir.Api.Tests;

internal sealed class ApiScenario(ApiFixture api)
{
    public Group Group { get; } = Group.Create("Thursday Futsal", ApiFixture.Now);

    public Member Organizer { get; private set; } = null!;

    public async Task StartAsync()
    {
        Organizer = CreateMember("Organizer");
        Group.IssueConnectionCode($"{Guid.NewGuid()}", ApiFixture.Now);
        Group.TryConnectChat(Group.ConnectionCode!, -NewTelegramId(), Organizer.TelegramUserId!.Value, ApiFixture.Now);
        await SaveAsync(Group, Organizer);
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

    public async Task SaveAsync(params object[] entities)
    {
        await using var dbContext = api.Postgres.CreateContext();
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync();
    }

    public static long NewTelegramId() => Random.Shared.NextInt64(1, 1L << 50);
}
