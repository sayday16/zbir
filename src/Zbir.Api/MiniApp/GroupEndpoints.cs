using System.Security.Claims;
using Zbir.Infrastructure.Games;
using Zbir.Infrastructure.Statistics;

namespace Zbir.Api.MiniApp;

internal static class GroupEndpoints
{
    public static void MapGroups(this IEndpointRouteBuilder api)
    {
        api.MapGet("/groups", (ClaimsPrincipal user, GameAccess access, CancellationToken cancellationToken) =>
            access.GetGroupsAsync(user.GetTelegramUserId(), cancellationToken));

        api.MapGet("/groups/{groupId:guid}/games", (
            Guid groupId,
            ClaimsPrincipal user,
            GameAccess access,
            CancellationToken cancellationToken) =>
            access.GetGamesAsync(user.GetTelegramUserId(), groupId, cancellationToken));

        api.MapGet("/groups/{groupId:guid}/chat", (
            Guid groupId,
            ClaimsPrincipal user,
            ChatSummaryService chats,
            CancellationToken cancellationToken) =>
            chats.GetAsync(user.GetTelegramUserId(), groupId, cancellationToken));

        api.MapGet("/groups/{groupId:guid}/statistics", (
            Guid groupId,
            string? month,
            ClaimsPrincipal user,
            StatisticsService statistics,
            CancellationToken cancellationToken) =>
            statistics.GetAsync(user.GetTelegramUserId(), groupId, month, cancellationToken));

        api.MapPut("/groups/{groupId:guid}/format", (
            Guid groupId,
            GroupFormatRequest request,
            ClaimsPrincipal user,
            FormatService formats,
            CancellationToken cancellationToken) =>
            formats.SetForGroupAsync(
                user.GetTelegramUserId(),
                groupId,
                request.Format,
                request.TeamCount,
                cancellationToken));
    }

    private sealed record GroupFormatRequest(MatchFormatState Format, int TeamCount);
}
