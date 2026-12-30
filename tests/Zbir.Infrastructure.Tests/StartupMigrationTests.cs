using Npgsql;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Tests;

public sealed class StartupMigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Apply_EmptyDatabase_CreatesTablesOnce()
    {
        var connectionString = await CreateDatabaseAsync();
        Assert.False(await StartupMigration.IsUpToDateAsync(connectionString));

        await StartupMigration.ApplyAsync(connectionString);
        await StartupMigration.ApplyAsync(connectionString);

        Assert.True(await StartupMigration.IsUpToDateAsync(connectionString));
    }

    [Fact]
    public async Task Apply_DatabaseOfPreviousVersion_AddsLatestMigration()
    {
        var connectionString = await CreateDatabaseAsync();
        await StartupMigration.ApplyAsync(connectionString);
        await ExecuteAsync(
            connectionString,
            """
            DROP TABLE "HandledUpdates";
            DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" LIKE '%_AddHandledUpdates'
            """);
        Assert.False(await StartupMigration.IsUpToDateAsync(connectionString));

        await StartupMigration.ApplyAsync(connectionString);

        await ExecuteAsync(connectionString, """SELECT * FROM "HandledUpdates" """);
    }

    private async Task<string> CreateDatabaseAsync()
    {
        var name = $"empty_{Guid.NewGuid():N}";
        await ExecuteAsync(postgres.ConnectionString, $"CREATE DATABASE {name}");

        return new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Database = name }.ConnectionString;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
