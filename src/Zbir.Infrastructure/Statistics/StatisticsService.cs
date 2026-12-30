using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Zbir.Domain;
using Zbir.Domain.Games;
using Zbir.Domain.Statistics;
using Zbir.Infrastructure.Games;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Statistics;

public sealed class StatisticsService(ZbirDbContext dbContext)
{
    private const string MonthFormat = "yyyy-MM";

    public async Task<GroupStatistics> GetAsync(
        long telegramUserId,
        Guid groupId,
        string? month,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            cancellationToken);
        var callerId = await dbContext.Members
            .Where(member => member.GroupId == groupId && member.TelegramUserId == telegramUserId)
            .Select(member => (Guid?)member.Id)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new GameException(GameErrorKind.NotFound, GameErrors.NotFound);
        var (players, matches) = await LoadAsync(groupId, ParseMonth(month), cancellationToken);
        var minPairMatches = month is null ? PlayerPair.MinMatchesOverall : PlayerPair.MinMatchesInMonth;

        return new GroupStatistics(
            callerId,
            month,
            await GetMonthsAsync(groupId, cancellationToken),
            players,
            GetLeaders(players, player => player.Goals),
            GetLeaders(players, player => player.Wins),
            GetLeaders(players, player => player.LongestStreak),
            minPairMatches,
            [
                .. Leaderboard
                    .Rank(
                        StatisticsCalculator.CalculatePairs(matches)
                            .Where(pair => pair.Matches >= minPairMatches)
                            .OrderByDescending(pair => pair.Matches)
                            .ThenBy(pair => pair.FirstMemberId)
                            .ThenBy(pair => pair.SecondMemberId),
                        pair => (double)pair.Wins / pair.Matches)
                    .Select(ranked => new PairRow(
                        ranked.Place,
                        ranked.Item.FirstMemberId,
                        ranked.Item.SecondMemberId,
                        ranked.Item.Matches,
                        ranked.Item.Wins))
            ]);
    }

    public async Task<MonthLeaders> GetMonthLeadersAsync(
        Guid groupId,
        DateOnly month,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            cancellationToken);
        var (players, _) = await LoadAsync(groupId, month, cancellationToken);

        return new MonthLeaders(
            players,
            GetLeaders(players, player => player.Goals),
            GetLeaders(players, player => player.Wins));
    }

    public async Task<IReadOnlyList<PlayerRow>> GetPlayersAsync(Guid groupId, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            cancellationToken);

        return (await LoadAsync(groupId, month: null, cancellationToken)).Players;
    }

    private async Task<(IReadOnlyList<PlayerRow> Players, IReadOnlyCollection<Match> Matches)> LoadAsync(
        Guid groupId,
        DateOnly? month,
        CancellationToken cancellationToken)
    {
        var (from, to) = GetPeriod(month);
        var members = await dbContext.Members.AsNoTracking()
            .Where(member => member.GroupId == groupId)
            .OrderBy(member => member.DisplayName)
            .ThenBy(member => member.Id)
            .ToListAsync(cancellationToken);
        var periodGames = dbContext.Games.Where(
            game => game.GroupId == groupId && game.StartsAt >= from && game.StartsAt < to);
        var games = await periodGames.AsNoTracking()
            .Include(game => game.Attendances)
            .ToListAsync(cancellationToken);
        var matches = await dbContext.Matches.AsNoTracking()
            .Include(match => match.Players)
            .Include(match => match.Goals)
            .Include(match => match.Substitutions)
            .Where(match => match.GroupId == groupId
                && match.IsFinished
                && periodGames.Any(game => game.Id == match.GameId))
            .OrderBy(match => match.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        PlayerRow[] players =
        [
            .. members.Select(member => GetPlayer(
                member.Id,
                member.DisplayName,
                StatisticsCalculator.Calculate(member.Id, games, matches)))
        ];

        return (players, matches);
    }

    private async Task<IReadOnlyList<string>> GetMonthsAsync(Guid groupId, CancellationToken cancellationToken)
    {
        var starts = await dbContext.Games
            .Where(game => game.GroupId == groupId
                && (game.Attendances.Any()
                    || dbContext.Matches.Any(match => match.GameId == game.Id && match.IsFinished)))
            .OrderByDescending(game => game.StartsAt)
            .Select(game => game.StartsAt)
            .ToListAsync(cancellationToken);

        return
        [
            .. starts
                .Select(start => KyivTime.ToLocal(start).ToString(MonthFormat, CultureInfo.InvariantCulture))
                .Distinct()
        ];
    }

    private static DateOnly? ParseMonth(string? month)
    {
        if (month is null)
        {
            return null;
        }

        if (!DateOnly.TryParseExact(
                month,
                MonthFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var start)
            || start.Year is < 2000 or > 2100)
        {
            throw new GameException(GameErrorKind.Invalid, GameErrors.MonthInvalid);
        }

        return start;
    }

    private static (DateTimeOffset From, DateTimeOffset To) GetPeriod(DateOnly? month)
    {
        if (month is not { } start)
        {
            return (DateTimeOffset.MinValue, DateTimeOffset.MaxValue);
        }

        return (
            KyivTime.FromLocal(start.ToDateTime(TimeOnly.MinValue)),
            KyivTime.FromLocal(start.AddMonths(1).ToDateTime(TimeOnly.MinValue)));
    }

    private static PlayerRow GetPlayer(Guid memberId, string displayName, PlayerStatistics statistics) => new(
        memberId,
        displayName,
        statistics.GamesAttended,
        statistics.Matches,
        statistics.Wins,
        statistics.Goals,
        (long)statistics.KnownPlayTime.TotalMilliseconds,
        statistics.MatchesWithUnknownTime,
        statistics.LongestStreak);

    private static IReadOnlyList<LeaderRow> GetLeaders(IEnumerable<PlayerRow> players, Func<PlayerRow, int> value) =>
    [
        .. Leaderboard
            .Rank(players, player => value(player))
            .Select(ranked => new LeaderRow(ranked.Place, ranked.Item.MemberId, value(ranked.Item)))
    ];
}
