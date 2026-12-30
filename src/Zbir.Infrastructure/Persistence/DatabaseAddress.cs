using Npgsql;

namespace Zbir.Infrastructure.Persistence;

public static class DatabaseAddress
{
    private const int DefaultPort = 5432;
    private const int SleepingDatabaseIdleSeconds = 60;

    public static string Parse(string connectionString)
    {
        var trimmed = connectionString.Trim();

        if (!trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)
            && !trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var address)
            || address.UserInfo.Split(':') is not [var user, var password])
        {
            throw new InvalidOperationException("The database address is not valid.");
        }

        return new NpgsqlConnectionStringBuilder
        {
            Host = address.Host,
            Port = address.Port > 0 ? address.Port : DefaultPort,
            Username = Uri.UnescapeDataString(user),
            Password = Uri.UnescapeDataString(password),
            Database = Uri.UnescapeDataString(address.AbsolutePath.TrimStart('/')),
            SslMode = address.Query.Contains("sslmode=disable", StringComparison.Ordinal)
                ? SslMode.Disable
                : SslMode.VerifyFull
        }.ConnectionString;
    }

    public static string? ForSleepingDatabase(string? connectionString) =>
        string.IsNullOrWhiteSpace(connectionString)
            ? connectionString
            : new NpgsqlConnectionStringBuilder(Parse(connectionString))
            {
                ConnectionIdleLifetime = SleepingDatabaseIdleSeconds,
                GssEncryptionMode = GssEncryptionMode.Disable
            }.ConnectionString;
}
