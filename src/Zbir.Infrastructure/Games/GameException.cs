namespace Zbir.Infrastructure.Games;

public enum GameErrorKind
{
    Invalid = 1,
    Forbidden = 2,
    NotFound = 3,
    Conflict = 4
}

public sealed class GameException(GameErrorKind kind, string code, string? detail = null) : Exception(code)
{
    public GameErrorKind Kind { get; } = kind;

    public string Code { get; } = code;

    public string? Detail { get; } = detail;
}
