using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zbir.Infrastructure.Games;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(StartMatchAction), "startMatch")]
[JsonDerivedType(typeof(CancelMatchAction), "cancelMatch")]
[JsonDerivedType(typeof(ScoreGoalAction), "scoreGoal")]
[JsonDerivedType(typeof(UndoGoalAction), "undoGoal")]
[JsonDerivedType(typeof(SubstituteAction), "substitute")]
[JsonDerivedType(typeof(UndoSubstitutionAction), "undoSubstitution")]
[JsonDerivedType(typeof(PauseMatchAction), "pauseMatch")]
[JsonDerivedType(typeof(ResumeMatchAction), "resumeMatch")]
[JsonDerivedType(typeof(FinishByTimeAction), "finishByTime")]
[JsonDerivedType(typeof(MovePlayerAction), "movePlayer")]
[JsonDerivedType(typeof(HandOverAction), "handOver")]
public abstract record RecorderAction(Guid Id)
{
    internal string ToJson() => JsonSerializer.Serialize(this, JsonSerializerOptions.Web);

    internal static RecorderAction FromJson(string json) =>
        JsonSerializer.Deserialize<RecorderAction>(json, JsonSerializerOptions.Web)!;
}

public sealed record StartMatchAction(
    Guid Id,
    Guid MatchId,
    Guid FirstTeamId,
    Guid SecondTeamId,
    DateTimeOffset StartedAt,
    IReadOnlyList<Guid>? BenchMemberIds = null) : RecorderAction(Id);

public sealed record CancelMatchAction(Guid Id, Guid MatchId) : RecorderAction(Id);

public sealed record ScoreGoalAction(Guid Id, Guid MatchId, Guid MemberId, long ElapsedMs) : RecorderAction(Id);

public sealed record UndoGoalAction(Guid Id, Guid MatchId) : RecorderAction(Id);

public sealed record SubstituteAction(
    Guid Id,
    Guid MatchId,
    Guid OutMemberId,
    Guid InMemberId,
    long ElapsedMs) : RecorderAction(Id);

public sealed record UndoSubstitutionAction(Guid Id, Guid MatchId) : RecorderAction(Id);

public sealed record PauseMatchAction(Guid Id, Guid MatchId, DateTimeOffset PausedAt) : RecorderAction(Id);

public sealed record ResumeMatchAction(Guid Id, Guid MatchId, DateTimeOffset ResumedAt) : RecorderAction(Id);

public sealed record FinishByTimeAction(Guid Id, Guid MatchId, long ElapsedMs) : RecorderAction(Id);

public sealed record MovePlayerAction(Guid Id, Guid MemberId, Guid TeamId) : RecorderAction(Id);

public sealed record HandOverAction(Guid Id, Guid MemberId) : RecorderAction(Id);
