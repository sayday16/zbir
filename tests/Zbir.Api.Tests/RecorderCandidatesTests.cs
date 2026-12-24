namespace Zbir.Api.Tests;

[Collection(ApiCollection.Name)]
public class RecorderCandidatesTests(ApiFixture api)
{
    [Fact]
    public async Task State_MarksOrganizerAndSittingTeam()
    {
        var evening = new GameEvening(api);
        await evening.StartAsync();

        var state = await evening.GetStateAsync(evening.Player(1));

        Assert.Equal(
            new[] { evening.Scenario.Organizer.Id, evening.Player(3, 1).Id, evening.Player(3, 2).Id }.Order(),
            state.Members.Where(member => member.CanRecord).Select(member => member.Id).Order());
    }
}
