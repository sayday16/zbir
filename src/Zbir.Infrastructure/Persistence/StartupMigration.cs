using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Zbir.Infrastructure.Persistence;

public static class StartupMigration
{
    private static readonly string LatestMigration = typeof(ZbirDbContext).Assembly.GetTypes()
        .Select(type => type.GetCustomAttribute<MigrationAttribute>()?.Id)
        .OfType<string>()
        .Max(StringComparer.Ordinal)!;

    public static async Task ApplyAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        if (await IsUpToDateAsync(connectionString, cancellationToken))
        {
            return;
        }

        var options = new DbContextOptionsBuilder<ZbirDbContext>().UseNpgsql(connectionString).Options;
        await using var dbContext = new ZbirDbContext(options);
        await dbContext.Database.MigrateAsync(cancellationToken);
    }

    public static async Task<bool> IsUpToDateAsync(
        string connectionString,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """SELECT EXISTS (SELECT FROM "__EFMigrationsHistory" WHERE "MigrationId" = $1)""",
            connection)
        {
            Parameters = { new() { Value = LatestMigration } }
        };

        try
        {
            return await command.ExecuteScalarAsync(cancellationToken) is true;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            return false;
        }
    }
}
