using Zbir.Infrastructure.Games;

namespace Zbir.Api.MiniApp;

internal static class GameEndpoints
{
    public static void MapGames(this IEndpointRouteBuilder api)
    {
        var game = api.MapGroup("/games/{gameId:guid}");

        game.MapGet("/", ([AsParameters] GameContext context) => context.ChangeAsync(_ => Task.CompletedTask));

        game.MapPut("/teams", (TeamsRequest request, GameSetupService setup, [AsParameters] GameContext context) =>
            context.ChangeAsync(caller => setup.SetTeamsAsync(caller, request.Lineups, context.CancellationToken)));

        game.MapPost("/attendance", (
            AttendanceRequest request,
            GameSetupService setup,
            [AsParameters] GameContext context) =>
            context.ChangeAsync(
                caller => setup.ConfirmAttendanceAsync(caller, request.MemberIds, context.CancellationToken)));

        game.MapDelete("/attendance/{memberId:guid}", (
            Guid memberId,
            GameSetupService setup,
            [AsParameters] GameContext context) =>
            context.ChangeAsync(
                caller => setup.RevokeAttendanceAsync(caller, memberId, context.CancellationToken)));

        game.MapPost("/matches", (
            PlayedMatchInput input,
            MatchReportService reports,
            [AsParameters] GameContext context) =>
            context.ChangeAsync(caller => reports.RecordAsync(caller, input, context.CancellationToken)));

        game.MapPut("/matches/{matchId:guid}", (
            Guid matchId,
            MatchReportInput input,
            MatchReportService reports,
            [AsParameters] GameContext context) =>
            context.ChangeAsync(caller => reports.CorrectAsync(caller, matchId, input, context.CancellationToken)));
    }

    private sealed record TeamsRequest(IReadOnlyList<IReadOnlyList<Guid>> Lineups);

    private sealed record AttendanceRequest(IReadOnlyList<Guid> MemberIds);
}
