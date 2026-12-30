using Zbir.Api.Jobs;
using Zbir.Infrastructure.Balancing;
using Zbir.Infrastructure.Games;
using Zbir.Infrastructure.Voting;

namespace Zbir.Api.MiniApp;

internal static class GameEndpoints
{
    public static void MapGames(this IEndpointRouteBuilder api)
    {
        var game = api.MapGroup("/games/{gameId:guid}");

        game.MapGet("/", ([AsParameters] GameContext context) => context.ChangeAsync(_ => Task.CompletedTask));

        game.MapPut("/teams", (TeamsRequest request, GameSetupService setup, [AsParameters] GameContext context) =>
            context.ChangeAsync(caller => setup.SetTeamsAsync(caller, request.Lineups, context.CancellationToken)));

        game.MapPost("/teams/proposal", async (
            TeamsRequest request,
            TeamProposalService proposals,
            [AsParameters] GameContext context) =>
            await proposals.ProposeAsync(
                await context.GetCallerAsync(),
                request.Lineups,
                context.CancellationToken));

        game.MapPut("/format", (MatchFormatState request, FormatService formats, [AsParameters] GameContext context) =>
            context.ChangeAsync(caller => formats.SetForGameAsync(caller, request, context.CancellationToken)));

        game.MapPost("/attendance", (
            AttendanceRequest request,
            GameSetupService setup,
            [AsParameters] GameContext context) =>
            context.ChangeAsync(
                caller => setup.ConfirmAttendanceAsync(caller, request.MemberIds, context.CancellationToken)))
            .NotifiesJobs();

        game.MapDelete("/attendance/{memberId:guid}", (
            Guid memberId,
            GameSetupService setup,
            [AsParameters] GameContext context) =>
            context.ChangeAsync(
                caller => setup.RevokeAttendanceAsync(caller, memberId, context.CancellationToken)))
            .NotifiesJobs();

        game.MapPut("/player-vote", (
            PlayerVoteRequest request,
            PlayerVoteService votes,
            [AsParameters] GameContext context) =>
            context.ChangeAsync(
                caller => votes.VoteAsync(caller, request.CandidateId, context.CancellationToken)));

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

        game.MapPost("/recording", (
            TakeRecordingRequest request,
            RecordingService recording,
            [AsParameters] GameContext context) =>
            context.ChangeAsync(
                caller => recording.TakeAsync(caller, request.TakesOver, context.CancellationToken)));

        game.MapPost("/recording/{sessionId:guid}/actions", async (
            Guid sessionId,
            ActionsRequest request,
            RecordingService recording,
            [AsParameters] GameContext context) =>
        {
            IReadOnlyList<ActionResult> results = [];
            var state = await context.ChangeAsync(async caller => results = await recording.SubmitAsync(
                caller,
                sessionId,
                request.Actions,
                context.CancellationToken));

            return new ActionsResponse(results, state);
        });

        game.MapGet("/late-actions", async (LateActionService lateActions, [AsParameters] GameContext context) =>
            await lateActions.GetAsync(await context.GetCallerAsync(), context.CancellationToken));

        game.MapPost("/late-actions/{actionId:guid}/review", (
            Guid actionId,
            LateActionService lateActions,
            [AsParameters] GameContext context) =>
            context.ChangeAsync(
                caller => lateActions.MarkReviewedAsync(caller, actionId, context.CancellationToken)));
    }

    private sealed record TeamsRequest(IReadOnlyList<IReadOnlyList<Guid>> Lineups);

    private sealed record AttendanceRequest(IReadOnlyList<Guid> MemberIds);

    private sealed record PlayerVoteRequest(Guid CandidateId);

    private sealed record TakeRecordingRequest(bool TakesOver = false);

    private sealed record ActionsRequest(IReadOnlyList<RecorderAction> Actions);
}
