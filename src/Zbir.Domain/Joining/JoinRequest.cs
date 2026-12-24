using Zbir.Domain.Groups;
using Zbir.Domain.Payments;

namespace Zbir.Domain.Joining;

public sealed class JoinRequest
{
    private const int MinWordLetters = 2;

    private JoinRequest(Guid id, Guid groupId, long telegramUserId, DateTimeOffset requestedAt)
    {
        Id = id;
        GroupId = groupId;
        TelegramUserId = telegramUserId;
        RequestedAt = requestedAt;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public long TelegramUserId { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    public string? FullName { get; private set; }

    public static JoinRequest Create(Guid groupId, long telegramUserId, DateTimeOffset requestedAt) =>
        new(Guid.CreateVersion7(), groupId, telegramUserId, requestedAt.ToUniversalTime());

    public bool TrySetFullName(string fullName)
    {
        var name = fullName.Trim();

        if (name.Length > Member.DisplayNameMaxLength
            || !PersonName.Parse(name).IsFullName
            || HasShortenedWord(name))
        {
            return false;
        }

        FullName = name;

        return true;
    }

    public Member? FindUnlinkedMember(IEnumerable<Member> members)
    {
        if (FullName is null)
        {
            return null;
        }

        var name = PersonName.Parse(FullName);
        Member[] sameNames =
        [
            .. members.Where(member => member.GroupId == GroupId
                && member.TelegramUserId is null
                && PersonName.Parse(member.DisplayName).IsSameFullName(name))
        ];

        return sameNames is [var member] ? member : null;
    }

    public Member Approve(Member? existingMember, DateTimeOffset approvedAt)
    {
        var member = existingMember
            ?? Member.Create(
                GroupId,
                FullName ?? throw new InvalidOperationException("Full name is required."),
                approvedAt);

        if (member.GroupId != GroupId)
        {
            throw new ArgumentException("Member belongs to another group.", nameof(existingMember));
        }

        member.LinkTelegram(TelegramUserId);

        return member;
    }

    private static bool HasShortenedWord(string name) =>
        name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Any(word => word.Count(char.IsLetter) < MinWordLetters);
}
