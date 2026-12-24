using System.Security.Claims;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.MiniApp;

internal sealed record GameContext(
    Guid GameId,
    ClaimsPrincipal User,
    GameAccess Access,
    GameStateService States,
    CancellationToken CancellationToken)
{
    public Task<GameCaller> GetCallerAsync() =>
        Access.GetCallerAsync(User.GetTelegramUserId(), GameId, CancellationToken);

    public async Task<GameState> ChangeAsync(Func<GameCaller, Task> change)
    {
        var caller = await GetCallerAsync();
        await change(caller);

        return await States.GetAsync(caller, CancellationToken);
    }
}
