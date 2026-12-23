using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Groups;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Payments;

internal static class PaymentQueries
{
    public static async Task<Group> LockGroupAsync(
        this ZbirDbContext dbContext,
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var groups = await dbContext.Groups
            .FromSql($"""SELECT * FROM "Groups" WHERE "Id" = {groupId} FOR NO KEY UPDATE""")
            .ToListAsync(cancellationToken);

        return groups.SingleOrDefault() ?? throw new PaymentException("Group is not found.");
    }

    public static async Task<IReadOnlyList<Member>> GetMembersAsync(
        this ZbirDbContext dbContext,
        Guid groupId,
        IReadOnlyCollection<Guid> memberIds,
        CancellationToken cancellationToken)
    {
        var members = await dbContext.Members
            .Where(member => member.GroupId == groupId && memberIds.Contains(member.Id))
            .ToListAsync(cancellationToken);

        return members.Count == memberIds.Distinct().Count()
            ? members
            : throw new PaymentException("Member is not found in this group.");
    }
}
