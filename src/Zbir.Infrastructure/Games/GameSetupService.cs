using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Games;

public sealed class GameSetupService(
    ZbirDbContext dbContext,
    AttendanceService attendance,
    TimeProvider timeProvider)
{
    public async Task SetTeamsAsync(
        GameCaller caller,
        IReadOnlyList<IReadOnlyList<Guid>> lineups,
        CancellationToken cancellationToken)
    {
        caller.EnsureOrganizer();
        Guid[] memberIds = [.. lineups.SelectMany(lineup => lineup)];

        if (lineups.Count is < Game.MinTeams or > Game.MaxTeams)
        {
            throw new GameException(GameErrorKind.Invalid, GameErrors.TeamCount);
        }

        if (memberIds.Distinct().Count() != memberIds.Length)
        {
            throw new GameException(GameErrorKind.Invalid, GameErrors.PlayerInTwoTeams);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.LockGroupAsync(caller.GroupId, cancellationToken);
        var members = await dbContext.LoadMembersAsync(caller.GroupId, memberIds, cancellationToken);
        var game = await dbContext.LoadGameAsync(caller.GameId, cancellationToken);

        if (game.Teams.Count != lineups.Count
            && await dbContext.Matches.AnyAsync(match => match.GameId == game.Id, cancellationToken))
        {
            throw new GameException(GameErrorKind.Conflict, GameErrors.TeamsInUse);
        }

        game.SetTeams([.. lineups.Select(lineup => lineup.Select(id => members[id]).ToArray())]);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ConfirmAttendanceAsync(
        GameCaller caller,
        IReadOnlyCollection<Guid> memberIds,
        CancellationToken cancellationToken)
    {
        caller.EnsureOrganizer();
        await dbContext.LoadMembersAsync(caller.GroupId, memberIds, cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (await dbContext.Games.AnyAsync(
            game => game.Id == caller.GameId && game.StartsAt > now,
            cancellationToken))
        {
            throw new GameException(GameErrorKind.Conflict, GameErrors.GameNotStarted);
        }

        await attendance.ConfirmAsync(caller.GameId, memberIds, cancellationToken);
    }

    public async Task RevokeAttendanceAsync(GameCaller caller, Guid memberId, CancellationToken cancellationToken)
    {
        caller.EnsureOrganizer();
        await dbContext.LoadMembersAsync(caller.GroupId, [memberId], cancellationToken);
        await attendance.RevokeAsync(caller.GameId, memberId, cancellationToken);
    }
}
