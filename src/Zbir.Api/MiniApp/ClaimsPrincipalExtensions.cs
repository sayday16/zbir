using System.Globalization;
using System.Security.Claims;

namespace Zbir.Api.MiniApp;

internal static class ClaimsPrincipalExtensions
{
    public static long GetTelegramUserId(this ClaimsPrincipal user) =>
        long.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture);
}
