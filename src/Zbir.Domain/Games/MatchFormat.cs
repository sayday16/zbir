namespace Zbir.Domain.Games;

public sealed record MatchFormat
{
    public const int MaxMinutes = 120;
    public const int MaxGoalLimit = 20;
    public const int MaxPlayersOnField = 11;

    public static readonly MatchFormat Default = new(minutes: 7, goalLimit: 2, playersOnField: 5);

    public MatchFormat(int minutes, int? goalLimit, int playersOnField)
    {
        EnsureInRange(minutes, MaxMinutes, nameof(minutes));
        EnsureInRange(goalLimit ?? 1, MaxGoalLimit, nameof(goalLimit));
        EnsureInRange(playersOnField, MaxPlayersOnField, nameof(playersOnField));
        Minutes = minutes;
        GoalLimit = goalLimit;
        PlayersOnField = playersOnField;
    }

    public int Minutes { get; private init; }

    public int? GoalLimit { get; private init; }

    public int PlayersOnField { get; private init; }

    public TimeSpan RegularTime => TimeSpan.FromMinutes(Minutes);

    private static void EnsureInRange(int value, int max, string name)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, max, name);
    }
}
