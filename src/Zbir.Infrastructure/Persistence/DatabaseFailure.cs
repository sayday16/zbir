using Npgsql;

namespace Zbir.Infrastructure.Persistence;

public static class DatabaseFailure
{
    public static bool IsTemporary(Exception exception) =>
        exception is NpgsqlException { IsTransient: true }
        || exception.InnerException is { } innerException && IsTemporary(innerException);
}
