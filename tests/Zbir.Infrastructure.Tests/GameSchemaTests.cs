using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Recording;
using Zbir.Domain.Statistics;

namespace Zbir.Infrastructure.Tests;

public class GameSchemaTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset StartsAt = new(2026, 1, 15, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SaveChanges_LiveMatch_RestoresWholeGame()
    {
        var evening = await SaveEveningAsync();
        var scorer = evening.FirstLineup[0];
        var match = Match.Start(evening.Game, 1, evening.FirstTeam, evening.SecondTeam, StartsAt);
        match.ScoreGoal(scorer.Id, TimeSpan.FromMinutes(1));
        match.ScoreGoal(scorer.Id, TimeSpan.FromMinutes(3));
        await SaveAsync(match);

        var statistics = await LoadStatisticsAsync(evening.Game.Id, scorer.Id);

        Assert.Equal(new PlayerStatistics(1, 1, 1, 2, TimeSpan.FromMinutes(3), 0, 1), statistics);
    }

    [Fact]
    public async Task SaveChanges_CorrectedMatch_ChangesStoredStatistics()
    {
        var evening = await SaveEveningAsync();
        var movedPlayer = evening.FirstLineup[0];
        await SaveAsync(Match.RecordPlayed(
            evening.Game,
            1,
            evening.FirstTeam,
            evening.SecondTeam,
            new MatchReport(evening.FirstLineup, evening.SecondLineup, [new ReportedGoal(movedPlayer.Id)])));

        await using (var dbContext = postgres.CreateContext())
        {
            var match = await LoadMatchAsync(dbContext, evening.Game.Id);
            match.Correct(new MatchReport(
                [evening.FirstLineup[1]],
                [movedPlayer, evening.SecondLineup[1]],
                [new ReportedGoal(evening.SecondLineup[1].Id)],
                TimeSpan.FromMinutes(5)));
            await dbContext.SaveChangesAsync();
        }

        var time = TimeSpan.FromMinutes(5);
        Assert.Equal(
            new PlayerStatistics(1, 1, 1, 0, time, 0, 1),
            await LoadStatisticsAsync(evening.Game.Id, movedPlayer.Id));
        Assert.Equal(
            new PlayerStatistics(0, 1, 0, 0, time, 0, 1),
            await LoadStatisticsAsync(evening.Game.Id, evening.FirstLineup[1].Id));
        Assert.Equal(
            new PlayerStatistics(0, 0, 0, 0, TimeSpan.Zero, 0, 0),
            await LoadStatisticsAsync(evening.Game.Id, evening.SecondLineup[0].Id));
    }

    [Fact]
    public async Task SaveChanges_FormatWithoutGoalLimit_IsRestored()
    {
        var evening = await SaveEveningAsync();
        var format = new MatchFormat(60, null, 6);

        await using (var dbContext = postgres.CreateContext())
        {
            (await LoadGameAsync(dbContext, evening.Game.Id)).SetOwnFormat(format);
            await dbContext.SaveChangesAsync();
        }

        await using var checkContext = postgres.CreateContext();
        var game = await LoadGameAsync(checkContext, evening.Game.Id);

        Assert.Equal((format, true), (game.Format, game.HasOwnFormat));
    }

    [Fact]
    public async Task Migrate_MatchesFromOldVersion_KeepSevenMinutesAndTwoGoals()
    {
        var connection = new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Database = "old_version" };
        await using var dbContext = new Persistence.ZbirDbContext(
            new DbContextOptionsBuilder<Persistence.ZbirDbContext>().UseNpgsql(connection.ConnectionString).Options);
        await dbContext.GetService<IMigrator>().MigrateAsync("AddMatchRecording");
        var ids = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Groups" ("Id", "Name", "CreatedAt", "GamePriceKopecks", "CreditsFullNameMatch")
            VALUES ({ids[0]}, 'Old Group', {StartsAt}, 2000, TRUE);
            INSERT INTO "Games" ("Id", "GroupId", "StartsAt", "CreatedAt")
            VALUES ({ids[1]}, {ids[0]}, {StartsAt}, {StartsAt});
            INSERT INTO "Teams" ("Id", "GroupId", "GameId", "Number")
            VALUES ({ids[2]}, {ids[0]}, {ids[1]}, 1), ({ids[3]}, {ids[0]}, {ids[1]}, 2);
            INSERT INTO "Matches" ("Id", "GroupId", "GameId", "Number", "FirstTeamId", "SecondTeamId", "IsFinished")
            VALUES ({ids[4]}, {ids[0]}, {ids[1]}, 1, {ids[2]}, {ids[3]}, TRUE),
                ({ids[5]}, {ids[0]}, {ids[1]}, 2, {ids[2]}, {ids[3]}, TRUE)
            """);

        await dbContext.Database.MigrateAsync();

        var group = await dbContext.Groups.SingleAsync();
        var matches = await dbContext.Matches.OrderBy(match => match.Number).ToListAsync();
        Assert.Equal((MatchFormat.Default, 3), (group.Format, group.TeamCount));
        Assert.Equal(MatchFormat.Default, (await dbContext.Games.SingleAsync()).Format);
        Assert.All(matches, match => Assert.Equal(MatchFormat.Default, match.Format));
        Assert.Equal([true, false], matches.Select(match => match.MustHaveWinner));
    }

    [Fact]
    public async Task SaveChanges_GameEdited_StoresTeamMoveAndRevokedAttendance()
    {
        var evening = await SaveEveningAsync();
        var member = evening.FirstLineup[0];

        await using (var dbContext = postgres.CreateContext())
        {
            var game = await LoadGameAsync(dbContext, evening.Game.Id);
            game.RevokeAttendance(member.Id);
            game.AssignPlayer(member, game.Teams.Single(team => team.Number == 2));
            await dbContext.SaveChangesAsync();
        }

        await using var checkContext = postgres.CreateContext();
        var storedGame = await LoadGameAsync(checkContext, evening.Game.Id);

        Assert.Empty(storedGame.Attendances);
        Assert.Equal(
            evening.SecondTeam.Id,
            storedGame.Players.Single(player => player.MemberId == member.Id).TeamId);
    }

    [Fact]
    public async Task Database_SamePlayerInBothTeams_IsRejected()
    {
        var evening = await SaveEveningAsync();
        var match = Match.Start(evening.Game, 1, evening.FirstTeam, evening.SecondTeam, StartsAt);
        await SaveAsync(match);

        await AssertRejectedAsync(
            PostgresErrorCodes.UniqueViolation,
            $"""
            INSERT INTO "MatchPlayers" ("MatchId", "MemberId", "GroupId", "Side")
            VALUES ({match.Id}, {evening.FirstLineup[0].Id}, {match.GroupId}, 2)
            """);
    }

    [Fact]
    public async Task Database_PlayerOfAnotherGroup_IsRejected()
    {
        var evening = await SaveEveningAsync();
        var stranger = (await SaveEveningAsync()).FirstLineup[0];
        var match = Match.Start(evening.Game, 1, evening.FirstTeam, evening.SecondTeam, StartsAt);
        await SaveAsync(match);

        foreach (var groupId in new[] { match.GroupId, stranger.GroupId })
        {
            await AssertRejectedAsync(
                PostgresErrorCodes.ForeignKeyViolation,
                $"""
                INSERT INTO "MatchPlayers" ("MatchId", "MemberId", "GroupId", "Side")
                VALUES ({match.Id}, {stranger.Id}, {groupId}, 1)
                """);
        }
    }

    [Fact]
    public async Task Database_GoalOfPlayerOutsideMatch_IsRejected()
    {
        var evening = await SaveEveningAsync();
        var match = Match.Start(evening.Game, 1, evening.FirstTeam, evening.SecondTeam, StartsAt);
        var outsider = Member.Create(match.GroupId, "Outsider", StartsAt);
        await SaveAsync(match, outsider);

        await AssertRejectedAsync(
            PostgresErrorCodes.ForeignKeyViolation,
            $"""
            INSERT INTO "Goals" ("Id", "MatchId", "MemberId", "GroupId")
            VALUES ({Guid.NewGuid()}, {match.Id}, {outsider.Id}, {match.GroupId})
            """);
    }

    [Fact]
    public async Task SaveChanges_TwoMatchesInProgress_IsRejected()
    {
        var evening = await SaveEveningAsync();
        await SaveAsync(Match.Start(evening.Game, 1, evening.FirstTeam, evening.SecondTeam, StartsAt));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => SaveAsync(Match.Start(evening.Game, 2, evening.FirstTeam, evening.SecondTeam, StartsAt)));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, (exception.InnerException as PostgresException)?.SqlState);
    }

    [Fact]
    public async Task SaveChanges_TwoActiveRecordings_IsRejected()
    {
        var evening = await SaveEveningAsync();
        var ended = RecordingSession.Start(evening.Game, evening.FirstLineup[0], StartsAt);
        ended.End(StartsAt);
        await SaveAsync(ended, RecordingSession.Start(evening.Game, evening.FirstLineup[0], StartsAt));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => SaveAsync(RecordingSession.Start(evening.Game, evening.SecondLineup[0], StartsAt)));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, (exception.InnerException as PostgresException)?.SqlState);
    }

    [Fact]
    public async Task Database_RecordingByPlayerOfAnotherGroup_IsRejected()
    {
        var evening = await SaveEveningAsync();
        var stranger = (await SaveEveningAsync()).FirstLineup[0];

        await AssertRejectedAsync(
            PostgresErrorCodes.ForeignKeyViolation,
            $"""
            INSERT INTO "RecordingSessions" ("Id", "GroupId", "GameId", "MemberId", "StartedAt")
            VALUES ({Guid.NewGuid()}, {evening.Game.GroupId}, {evening.Game.Id}, {stranger.Id}, {StartsAt})
            """);
    }

    private static Task<Game> LoadGameAsync(Persistence.ZbirDbContext dbContext, Guid gameId) =>
        dbContext.Games
            .Include(game => game.Attendances)
            .Include(game => game.Teams)
            .Include(game => game.Players)
            .AsSplitQuery()
            .SingleAsync(game => game.Id == gameId);

    private static Task<Match> LoadMatchAsync(Persistence.ZbirDbContext dbContext, Guid gameId) =>
        dbContext.Matches
            .Include(match => match.Players)
            .Include(match => match.Goals)
            .AsSplitQuery()
            .SingleAsync(match => match.GameId == gameId);

    private async Task<PlayerStatistics> LoadStatisticsAsync(Guid gameId, Guid memberId)
    {
        await using var dbContext = postgres.CreateContext();

        return StatisticsCalculator.Calculate(
            memberId,
            [await LoadGameAsync(dbContext, gameId)],
            [await LoadMatchAsync(dbContext, gameId)]);
    }

    private async Task<StoredEvening> SaveEveningAsync()
    {
        var group = Group.Create("Thursday Futsal", StartsAt);
        var members = Enumerable.Range(1, 4)
            .Select(number => Member.Create(group.Id, $"Test Player {number}", StartsAt))
            .ToArray();
        var game = Game.Create(group.Id, StartsAt, StartsAt);
        game.FormTeams(3);
        var firstTeam = game.Teams.Single(team => team.Number == 1);
        var secondTeam = game.Teams.Single(team => team.Number == 2);

        foreach (var member in members[..2])
        {
            game.AssignPlayer(member, firstTeam);
        }

        foreach (var member in members[2..])
        {
            game.AssignPlayer(member, secondTeam);
        }

        game.ConfirmAttendance(members[0], StartsAt);
        await SaveAsync([group, .. members, game]);

        return new StoredEvening(game, firstTeam, secondTeam, members[..2], members[2..]);
    }

    private async Task AssertRejectedAsync(string sqlState, FormattableString sql)
    {
        await using var dbContext = postgres.CreateContext();

        var exception = await Assert.ThrowsAsync<PostgresException>(
            () => dbContext.Database.ExecuteSqlInterpolatedAsync(sql));

        Assert.Equal(sqlState, exception.SqlState);
    }

    private async Task SaveAsync(params object[] entities)
    {
        await using var dbContext = postgres.CreateContext();
        dbContext.AddRange(entities);
        await dbContext.SaveChangesAsync();
    }

    private sealed record StoredEvening(
        Game Game,
        Team FirstTeam,
        Team SecondTeam,
        Member[] FirstLineup,
        Member[] SecondLineup);
}
