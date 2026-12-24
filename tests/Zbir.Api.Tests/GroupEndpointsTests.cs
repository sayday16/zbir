using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public class GroupEndpointsTests(ApiFixture api)
{
    [Fact]
    public async Task Health_WithoutSignature_IsAvailable()
    {
        Assert.Equal(HttpStatusCode.OK, (await api.CreateClient().GetAsync("/health")).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("tma user=%7B%22id%22%3A1001%7D&auth_date=1768845600&hash=00")]
    [InlineData("Bearer token")]
    public async Task Groups_WithoutValidSignature_IsUnauthorized(string? authorization)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            authorization is null ? null : AuthenticationHeaderValue.Parse(authorization);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/groups")).StatusCode);
    }

    [Fact]
    public async Task InvalidBody_InDevelopment_IsBadRequest()
    {
        await using var development = api.WithEnvironment("Development");
        var client = development.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "tma",
            SignedInitData.Create(ApiScenario.NewTelegramId(), ApiFixture.Now));

        var response = await client.PutAsJsonAsync($"/api/games/{Guid.NewGuid()}/teams", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Groups_Member_SeesOnlyOwnGroup()
    {
        var scenario = new ApiScenario(api);
        await scenario.StartAsync();
        await new ApiScenario(api).StartAsync();
        var player = scenario.CreateMember("Player");
        await scenario.SaveAsync(player);

        var organizerGroups = await scenario.ClientOf(scenario.Organizer)
            .GetFromJsonAsync<List<GroupSummary>>("/api/groups");
        var playerGroups = await scenario.ClientOf(player).GetFromJsonAsync<List<GroupSummary>>("/api/groups");
        var strangerGroups = await scenario.ClientOf(ApiScenario.NewTelegramId())
            .GetFromJsonAsync<List<GroupSummary>>("/api/groups");

        var format = new MatchFormatState(7, 2, 5);
        Assert.Equal([new GroupSummary(scenario.Group.Id, "Thursday Futsal", true, format, 3)], organizerGroups);
        Assert.Equal([new GroupSummary(scenario.Group.Id, "Thursday Futsal", false, format, 3)], playerGroups);
        Assert.Equal([], strangerGroups);
    }
}
