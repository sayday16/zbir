namespace Zbir.Infrastructure.Games;

public sealed record GroupSummary(
    Guid Id,
    string Name,
    bool IsOrganizer,
    MatchFormatState Format,
    int TeamCount);
