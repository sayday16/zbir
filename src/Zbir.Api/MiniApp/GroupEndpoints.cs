using System.Security.Claims;
using Zbir.Infrastructure.Games;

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
    }
}
