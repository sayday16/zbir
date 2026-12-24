using Zbir.Infrastructure.Games;

namespace Zbir.Api.MiniApp;

public sealed record ActionsResponse(IReadOnlyList<ActionResult> Results, GameState State);
