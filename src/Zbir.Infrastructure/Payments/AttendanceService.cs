using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Domain.Ledger;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Payments;

public sealed class AttendanceService(ZbirDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<int> ConfirmAsync(
        Guid gameId,
        IReadOnlyCollection<Guid> memberIds,
        CancellationToken cancellationToken = default)
    {
        var groupId = await GetGroupIdAsync(gameId, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var group = await dbContext.LockGroupAsync(groupId, cancellationToken);
        var game = await LoadGameAsync(gameId, cancellationToken);
        var members = await dbContext.GetMembersAsync(groupId, memberIds, cancellationToken);
        var chargedIds = LedgerHistory.GetActive(await LoadChargesAsync(game, cancellationToken))
            .Select(charge => charge.MemberId)
            .ToHashSet();
        var now = timeProvider.GetUtcNow();

        foreach (var member in members)
        {
            game.ConfirmAttendance(member, now);
        }

        var charges = members
            .Where(member => !chargedIds.Contains(member.Id))
            .Select(member => LedgerEntry.Charge(member, group.GamePriceKopecks, now, game.Id))
            .ToArray();
        dbContext.LedgerEntries.AddRange(charges);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return charges.Length;
    }

    public async Task<bool> RevokeAsync(Guid gameId, Guid memberId, CancellationToken cancellationToken = default)
    {
        var groupId = await GetGroupIdAsync(gameId, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.LockGroupAsync(groupId, cancellationToken);
        var game = await LoadGameAsync(gameId, cancellationToken);
        var charge = LedgerHistory.GetActive(await LoadChargesAsync(game, cancellationToken))
            .SingleOrDefault(charge => charge.MemberId == memberId);

        game.RevokeAttendance(memberId);

        if (charge is not null)
        {
            dbContext.LedgerEntries.Add(charge.Reverse(timeProvider.GetUtcNow()));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return charge is not null;
    }

    private async Task<Guid> GetGroupIdAsync(Guid gameId, CancellationToken cancellationToken) =>
        await dbContext.Games
            .Where(game => game.Id == gameId)
            .Select(game => (Guid?)game.GroupId)
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new PaymentException("Game is not found.");

    private Task<Game> LoadGameAsync(Guid gameId, CancellationToken cancellationToken) =>
        dbContext.Games
            .Include(game => game.Attendances)
            .SingleAsync(game => game.Id == gameId, cancellationToken);

    private Task<List<LedgerEntry>> LoadChargesAsync(Game game, CancellationToken cancellationToken) =>
        dbContext.LedgerEntries
            .Where(entry => entry.GroupId == game.GroupId && entry.GameId == game.Id)
            .ToListAsync(cancellationToken);
}
