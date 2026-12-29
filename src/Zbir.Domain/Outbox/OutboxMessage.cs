using Zbir.Domain.Games;
using Zbir.Domain.Reminders;
using Zbir.Domain.Statistics;
using Zbir.Domain.Voting;

namespace Zbir.Domain.Outbox;

public sealed class OutboxMessage
{
    public const int ReasonMaxLength = 500;

    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);
    public static readonly TimeSpan SendingTimeout = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan UsualRetryDelay = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan[] FirstRetryDelays =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)];

    private readonly List<OutboxButton> _buttons = [];

    private OutboxMessage(
        Guid id,
        Guid groupId,
        OutboxKind kind,
        long chatId,
        string text,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        Id = id;
        GroupId = groupId;
        Kind = kind;
        ChatId = chatId;
        Text = text;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        NextAttemptAt = createdAt;
        Status = OutboxStatus.Waiting;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public OutboxKind Kind { get; private set; }

    public long ChatId { get; private set; }

    public string Text { get; private set; }

    public IReadOnlyList<OutboxButton> Buttons => _buttons;

    public Guid? ReminderMemberId { get; private set; }

    public DateOnly? ReminderDate { get; private set; }

    public DateOnly? StatisticsMonth { get; private set; }

    public Guid? GameId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTimeOffset? LastAttemptAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public OutboxStatus Status { get; private set; }

    public string? Reason { get; private set; }

    public static OutboxMessage Create(
        Guid groupId,
        OutboxKind kind,
        long chatId,
        string text,
        DateTimeOffset createdAt,
        DateTimeOffset? expiresAt = null,
        params OutboxButton[] buttons)
    {
        if (kind is OutboxKind.Reminder or OutboxKind.MonthlyTop || IsAboutVoting(kind))
        {
            throw new ArgumentException("This kind of message has its own way to be created.", nameof(kind));
        }

        var message = Build(groupId, kind, chatId, text, createdAt, expiresAt ?? createdAt + Lifetime);
        message._buttons.AddRange(buttons);

        return message;
    }

    public static OutboxMessage CreateForReminder(
        Reminder reminder,
        long chatId,
        string text,
        DateTimeOffset createdAt)
    {
        var message = Build(
            reminder.GroupId,
            OutboxKind.Reminder,
            chatId,
            text,
            createdAt,
            ReminderSchedule.GetEnd(reminder.Date));
        message.ReminderMemberId = reminder.MemberId;
        message.ReminderDate = reminder.Date;

        return message;
    }

    public static OutboxMessage CreateForMonth(
        Guid groupId,
        long chatId,
        string text,
        DateOnly month,
        DateTimeOffset createdAt)
    {
        var message = Build(groupId, OutboxKind.MonthlyTop, chatId, text, createdAt, MonthlyTop.GetEnd(month));
        message.StatisticsMonth = new DateOnly(month.Year, month.Month, 1);

        return message;
    }

    public static OutboxMessage CreateForVoting(
        Game game,
        OutboxKind kind,
        long chatId,
        string text,
        DateTimeOffset createdAt)
    {
        if (!IsAboutVoting(kind))
        {
            throw new ArgumentException("This kind of message is not about voting.", nameof(kind));
        }

        var expiresAt = kind == OutboxKind.VotingOpened
            ? PlayerVoting.GetEnd(game.StartsAt)
            : PlayerVoting.GetResultEnd(game.StartsAt);
        var message = Build(game.GroupId, kind, chatId, text, createdAt, expiresAt);
        message.GameId = game.Id;

        return message;
    }

    public void StartAttempt(DateTimeOffset now)
    {
        EnsureStatus(OutboxStatus.Waiting);

        if (now < NextAttemptAt || now >= ExpiresAt)
        {
            throw new InvalidOperationException("It is not the time to send this message.");
        }

        Status = OutboxStatus.Sending;
        LastAttemptAt = now.ToUniversalTime();
        AttemptCount++;
    }

    public void ChangeText(string text)
    {
        EnsureStatus(OutboxStatus.Waiting);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        Text = text;
    }

    public void MoveChat(long newChatId)
    {
        EnsureStatus(OutboxStatus.Waiting);
        ChatId = newChatId;
    }

    public void ConfirmSent(DateTimeOffset now)
    {
        EnsureStatus(OutboxStatus.Sending);
        Finish(OutboxStatus.Sent, now, reason: null);
    }

    public void MarkUnconfirmed(DateTimeOffset now, string reason)
    {
        EnsureStatus(OutboxStatus.Sending);
        Finish(OutboxStatus.Unconfirmed, now, reason);
    }

    public void AssumeSent(DateTimeOffset now, string reason)
    {
        if (Status is not (OutboxStatus.Waiting or OutboxStatus.Sending))
        {
            throw new InvalidOperationException("The message is already finished.");
        }

        Finish(OutboxStatus.Unconfirmed, now, reason);
    }

    public void Reject(DateTimeOffset now, string reason)
    {
        EnsureStatus(OutboxStatus.Sending);
        Finish(OutboxStatus.Rejected, now, reason);
    }

    public void RetryLater(DateTimeOffset now, string reason, TimeSpan? minimumDelay = null)
    {
        EnsureStatus(OutboxStatus.Sending);
        var usualDelay = AttemptCount <= FirstRetryDelays.Length
            ? FirstRetryDelays[AttemptCount - 1]
            : UsualRetryDelay;
        var delay = minimumDelay > usualDelay ? minimumDelay.Value : usualDelay;
        var nextAttemptAt = now.ToUniversalTime() + delay;
        Status = OutboxStatus.Waiting;
        NextAttemptAt = nextAttemptAt < ExpiresAt ? nextAttemptAt : ExpiresAt;
        Reason = Shorten(reason);
    }

    public void Expire(DateTimeOffset now)
    {
        EnsureStatus(OutboxStatus.Waiting);
        Finish(OutboxStatus.Expired, now, Reason);
    }

    public void Cancel(DateTimeOffset now)
    {
        EnsureStatus(OutboxStatus.Waiting);
        Finish(OutboxStatus.Cancelled, now, Reason);
    }

    private static bool IsAboutVoting(OutboxKind kind) =>
        kind is OutboxKind.VotingOpened or OutboxKind.VotingResult;

    private static OutboxMessage Build(
        Guid groupId,
        OutboxKind kind,
        long chatId,
        string text,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        return new OutboxMessage(
            Guid.CreateVersion7(),
            groupId,
            kind,
            chatId,
            text,
            createdAt.ToUniversalTime(),
            expiresAt.ToUniversalTime());
    }

    private static string Shorten(string reason) =>
        reason.Length <= ReasonMaxLength ? reason : reason[..ReasonMaxLength];

    private void Finish(OutboxStatus status, DateTimeOffset now, string? reason)
    {
        Status = status;
        FinishedAt = now.ToUniversalTime();
        Reason = reason is null ? null : Shorten(reason);
    }

    private void EnsureStatus(OutboxStatus expected)
    {
        if (Status != expected)
        {
            throw new InvalidOperationException($"The message is {Status}, not {expected}.");
        }
    }
}
