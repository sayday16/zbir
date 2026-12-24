namespace Zbir.Domain.Recording;

public sealed class RecordedAction
{
    public const int ReasonMaxLength = 50;

    private RecordedAction(
        Guid id,
        Guid groupId,
        Guid gameId,
        Guid sessionId,
        string content,
        ActionOutcome outcome,
        string? reason,
        DateTimeOffset receivedAt)
    {
        Id = id;
        GroupId = groupId;
        GameId = gameId;
        SessionId = sessionId;
        Content = content;
        Outcome = outcome;
        Reason = reason;
        ReceivedAt = receivedAt;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public Guid GameId { get; private set; }

    public Guid SessionId { get; private set; }

    public string Content { get; private set; }

    public ActionOutcome Outcome { get; private set; }

    public string? Reason { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    public DateTimeOffset? ReviewedAt { get; private set; }

    public static RecordedAction Create(
        Guid id,
        RecordingSession session,
        string content,
        ActionOutcome outcome,
        string? reason,
        DateTimeOffset receivedAt) =>
        new(
            id,
            session.GroupId,
            session.GameId,
            session.Id,
            content,
            outcome,
            reason,
            receivedAt.ToUniversalTime());

    public void MarkReviewed(DateTimeOffset reviewedAt)
    {
        if (Outcome != ActionOutcome.Late)
        {
            throw new InvalidOperationException("Only a late action needs a review.");
        }

        ReviewedAt ??= reviewedAt.ToUniversalTime();
    }
}
