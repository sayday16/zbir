using Zbir.Domain.Groups;

namespace Zbir.Domain.Tests.Groups;

public class GroupChatTests
{
    private const long ChatId = -100500;
    private const long OrganizerId = 1001;

    private static readonly DateTimeOffset Now = new(2026, 1, 18, 13, 0, 0, TimeSpan.Zero);

    private readonly Group _group = Group.Create("Thursday Futsal", Now);

    [Fact]
    public void TryConnectChat_ValidCode_WorksOnce()
    {
        _group.IssueConnectionCode("test-code", Now);

        Assert.True(_group.TryConnectChat("test-code", ChatId, OrganizerId, Now.AddMinutes(1)));
        Assert.False(_group.TryConnectChat("test-code", ChatId - 1, OrganizerId + 1, Now.AddMinutes(1)));
        Assert.Equal(ChatId, _group.TelegramChatId);
        Assert.Equal(OrganizerId, _group.OrganizerTelegramId);
    }

    [Fact]
    public void TryConnectChat_WrongOrExpiredCode_IsRejected()
    {
        _group.IssueConnectionCode("test-code", Now);

        Assert.False(_group.TryConnectChat("other-code", ChatId, OrganizerId, Now));
        Assert.False(_group.TryConnectChat(
            "test-code",
            ChatId,
            OrganizerId,
            Now + Group.ConnectionCodeLifetime));
        Assert.Null(_group.TelegramChatId);
    }

    [Fact]
    public void MoveChat_ConnectedGroup_KeepsOrganizer()
    {
        _group.IssueConnectionCode("test-code", Now);
        _group.TryConnectChat("test-code", ChatId, OrganizerId, Now);

        _group.MoveChat(ChatId - 1);

        Assert.Equal(ChatId - 1, _group.TelegramChatId);
        Assert.Equal(OrganizerId, _group.OrganizerTelegramId);
    }
}
