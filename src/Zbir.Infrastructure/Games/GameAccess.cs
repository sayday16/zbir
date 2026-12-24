using Microsoft.EntityFrameworkCore;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Games;

public sealed class GameAccess(ZbirDbContext dbContext)
{
    public async Task<IReadOnlyList<GroupSummary>> GetGroupsAsync(
        long telegramUserId,
        CancellationToken cancellationToken) =>
        await dbContext.Groups
            .Where(group => dbContext.Members.Any(
                member => member.GroupId == group.Id && member.TelegramUserId == telegramUserId))
            .OrderBy(group => group.CreatedAt)
            .Select(group => new GroupSummary(group.Id, group.Name, group.OrganizerTelegramId == telegramUserId))
            .ToListAsync(cancellationToken);
}
