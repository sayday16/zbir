namespace Zbir.Domain.Groups;

public sealed class Member
{
    public const int DisplayNameMaxLength = 100;

    private Member(Guid id, Guid groupId, string displayName, DateTimeOffset createdAt)
    {
        Id = id;
        GroupId = groupId;
        DisplayName = displayName;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public string DisplayName { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public long? TelegramUserId { get; private set; }

    public static Member Create(Guid groupId, string displayName, DateTimeOffset createdAt)
    {
        if (groupId == Guid.Empty)
        {
            throw new ArgumentException("Group id is required.", nameof(groupId));
        }

        return new Member(
            Guid.CreateVersion7(),
            groupId,
            RequiredName.Normalize(displayName, DisplayNameMaxLength),
            createdAt.ToUniversalTime());
    }

    public void LinkTelegram(long telegramUserId)
    {
        if (TelegramUserId is not null && TelegramUserId != telegramUserId)
        {
            throw new InvalidOperationException("Member is linked to another Telegram account.");
        }

        TelegramUserId = telegramUserId;
    }
}
