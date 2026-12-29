using Zbir.Infrastructure.Voting;

namespace Zbir.Infrastructure.Games;

public sealed record GameState(
    Guid Id,
    Guid GroupId,
    DateTimeOffset StartsAt,
    DateTimeOffset ServerTime,
    Guid MyMemberId,
    bool IsOrganizer,
    MatchFormatState Format,
    int TeamCount,
    IReadOnlyList<GameMemberState> Members,
    IReadOnlyList<TeamState> Teams,
    IReadOnlyList<MatchState> Matches,
    TeamPair? NextPair,
    RecordingState? Recording,
    bool CanRecord,
    int LateActionCount,
    IReadOnlyList<IReadOnlyList<Guid>> PreviousLineups,
    VotingState Voting);

public sealed record GameMemberState(Guid Id, string Name, bool? WillCome, bool HasAttended, bool CanRecord);

public sealed record TeamState(Guid Id, int Number, IReadOnlyList<Guid> MemberIds);

public sealed record RecordingState(
    Guid MemberId,
    DateTimeOffset StartedAt,
    DateTimeOffset? LastActionAt,
    Guid? MySessionId);

public sealed record TeamPair(Guid FirstTeamId, Guid SecondTeamId);

public sealed record MatchState(
    Guid Id,
    int Number,
    Guid FirstTeamId,
    Guid SecondTeamId,
    IReadOnlyList<Guid> FirstLineup,
    IReadOnlyList<Guid> SecondLineup,
    IReadOnlyList<GoalState> Goals,
    int FirstScore,
    int SecondScore,
    DateTimeOffset? StartedAt,
    long? DurationMs,
    bool IsFinished,
    Guid? WinnerTeamId,
    MatchFormatState Format,
    bool MustHaveWinner,
    IReadOnlyList<Guid> BenchMemberIds,
    IReadOnlyList<Guid> GuestMemberIds,
    IReadOnlyList<SubstitutionState> Substitutions,
    DateTimeOffset? PausedAt,
    long PausedMs);

public sealed record GoalState(Guid MemberId, long? ElapsedMs);

public sealed record SubstitutionState(Guid OutMemberId, Guid InMemberId, long ElapsedMs);
