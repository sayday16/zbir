using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Games;

public sealed class MatchReportService(ZbirDbContext dbContext)
{
    public async Task RecordAsync(GameCaller caller, PlayedMatchInput input, CancellationToken cancellationToken)
    {
        caller.EnsureOrganizer();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.LockGroupAsync(caller.GroupId, cancellationToken);
        var matches = await dbContext.LoadMatchesAsync(caller.GameId, cancellationToken);

        if (matches.Any(match => match.Id == input.Id))
        {
            return;
        }

        if (matches.Any(match => !match.IsFinished))
        {
            throw new GameException(GameErrorKind.Conflict, GameErrors.MatchInProgress);
        }

        if (await dbContext.Matches.AnyAsync(match => match.Id == input.Id, cancellationToken))
        {
            throw new GameException(GameErrorKind.Conflict, GameErrors.MatchIdTaken);
        }

        var game = await dbContext.LoadGameAsync(caller.GameId, cancellationToken);
        var firstTeam = game.FindTeam(input.FirstTeamId);
        var secondTeam = game.FindTeam(input.SecondTeamId);
        var report = await CreateReportAsync(caller, input.Report, cancellationToken);
        dbContext.Matches.Add(GameRules.Apply(() => Match.RecordPlayed(
            game,
            matches.NextNumber(),
            firstTeam,
            secondTeam,
            report,
            input.Id)));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task CorrectAsync(
        GameCaller caller,
        Guid matchId,
        MatchReportInput input,
        CancellationToken cancellationToken)
    {
        caller.EnsureOrganizer();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.LockGroupAsync(caller.GroupId, cancellationToken);
        var match = (await dbContext.LoadMatchesAsync(caller.GameId, cancellationToken))
            .SingleOrDefault(match => match.Id == matchId)
            ?? throw new GameException(GameErrorKind.NotFound, GameErrors.MatchNotFound);
        var report = await CreateReportAsync(caller, input, cancellationToken);
        GameRules.Apply(() => match.Correct(report));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<MatchReport> CreateReportAsync(
        GameCaller caller,
        MatchReportInput input,
        CancellationToken cancellationToken)
    {
        var members = await dbContext.LoadMembersAsync(
            caller.GroupId,
            [.. input.FirstLineup, .. input.SecondLineup],
            cancellationToken);

        return new MatchReport(
            [.. input.FirstLineup.Select(id => members[id])],
            [.. input.SecondLineup.Select(id => members[id])],
            [.. input.Goals.Select(goal => new ReportedGoal(goal.MemberId, ToTime(goal.ElapsedMs)))],
            ToTime(input.DurationMs))
        {
            Bench = input.BenchMemberIds ?? [],
            Substitutions =
            [
                .. (input.Substitutions ?? []).Select(substitution => new ReportedSubstitution(
                    substitution.OutMemberId,
                    substitution.InMemberId,
                    GameRules.ToElapsed(substitution.ElapsedMs)))
            ]
        };
    }

    private static TimeSpan? ToTime(long? milliseconds) =>
        milliseconds is { } value ? GameRules.ToElapsed(value) : null;
}
