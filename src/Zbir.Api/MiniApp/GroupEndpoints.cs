using System.Security.Claims;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.MiniApp;

internal static class GroupEndpoints
{
    public static void MapGroups(this IEndpointRouteBuilder api) =>
        api.MapGet("/groups", (ClaimsPrincipal user, GameAccess access, CancellationToken cancellationToken) =>
            access.GetGroupsAsync(user.GetTelegramUserId(), cancellationToken));
}
