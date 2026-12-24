using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Recording;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Games;

public sealed class LateActionService(ZbirDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<LateAction>> GetAsync(GameCaller caller, CancellationToken cancellationToken)
    {
        caller.EnsureOrganizer();
        var actions = await (
            from action in dbContext.RecordedActions
            join session in dbContext.RecordingSessions on action.SessionId equals session.Id
            where action.GameId == caller.GameId
                && action.Outcome == ActionOutcome.Late
                && action.ReviewedAt == null
            orderby action.ReceivedAt, action.Id
            select new { session.MemberId, action.ReceivedAt, action.Content })
            .ToListAsync(cancellationToken);

        return
        [
            .. actions.Select(action => new LateAction(
                action.MemberId,
                action.ReceivedAt,
                RecorderAction.FromJson(action.Content)))
        ];
    }

    public async Task MarkReviewedAsync(GameCaller caller, Guid actionId, CancellationToken cancellationToken)
    {
        caller.EnsureOrganizer();
        var action = await dbContext.RecordedActions.SingleOrDefaultAsync(
            action => action.GameId == caller.GameId
                && action.Id == actionId
                && action.Outcome == ActionOutcome.Late,
            cancellationToken)
            ?? throw new GameException(GameErrorKind.NotFound, GameErrors.NotFound);
        action.MarkReviewed(timeProvider.GetUtcNow());
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
