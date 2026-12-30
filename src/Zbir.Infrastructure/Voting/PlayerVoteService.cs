using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Domain.Voting;
using Zbir.Infrastructure.Games;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Voting;

public sealed class PlayerVoteService(ZbirDbContext dbContext, TimeProvider timeProvider)
{
    public async Task VoteAsync(GameCaller caller, Guid candidateId, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.LockGroupAsync(caller.GroupId, cancellationToken);
        var game = await dbContext.LoadGameAsync(caller.GameId, cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (PlayerVoting.FindRefusal(game, caller.MemberId, candidateId, now) is { } refusal)
        {
            throw CreateError(refusal);
        }

        var vote = await dbContext.PlayerVotes.SingleOrDefaultAsync(
            vote => vote.GameId == game.Id && vote.VoterId == caller.MemberId,
            cancellationToken);

        if (vote is null)
        {
            dbContext.PlayerVotes.Add(PlayerVote.Create(game, caller.MemberId, candidateId, now));
        }
        else
        {
            vote.Change(game, candidateId, now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<VotingState> GetStateAsync(
        Game game,
        Guid memberId,
        CancellationToken cancellationToken)
    {
        var votes = await LoadVotesAsync(game.Id, cancellationToken);
        var result = PlayerVoting.CountVotes(game, votes);
        var phase = PlayerVoting.GetPhase(game, timeProvider.GetUtcNow());
        var isFinished = phase == VotingPhase.Finished;

        return new VotingState(
            phase,
            PlayerVoting.GetStart(game.StartsAt),
            PlayerVoting.GetEnd(game.StartsAt),
            result.VoterCount,
            votes.SingleOrDefault(vote => vote.VoterId == memberId && PlayerVoting.IsValid(game, vote))?.CandidateId,
            isFinished ? result.WinnerIds : [],
            isFinished ? result.WinnerVotes : 0);
    }

    public async Task<VotingResult> CountAsync(Game game, CancellationToken cancellationToken) =>
        PlayerVoting.CountVotes(game, await LoadVotesAsync(game.Id, cancellationToken));

    private Task<List<PlayerVote>> LoadVotesAsync(Guid gameId, CancellationToken cancellationToken) =>
        dbContext.PlayerVotes.AsNoTracking()
            .Where(vote => vote.GameId == gameId)
            .ToListAsync(cancellationToken);

    private static GameException CreateError(VoteRefusal refusal) => refusal switch
    {
        VoteRefusal.Closed => new GameException(GameErrorKind.Conflict, GameErrors.VotingClosed),
        VoteRefusal.VoterAbsent => new GameException(GameErrorKind.Forbidden, GameErrors.VoterAbsent),
        VoteRefusal.SelfVote => new GameException(GameErrorKind.Invalid, GameErrors.SelfVote),
        _ => new GameException(GameErrorKind.Invalid, GameErrors.CandidateAbsent)
    };
}
