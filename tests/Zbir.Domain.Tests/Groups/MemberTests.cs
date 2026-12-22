using Zbir.Domain.Groups;

namespace Zbir.Domain.Tests.Groups;

public class MemberTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 15, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_ValidData_KeepsGroupId()
    {
        var groupId = Guid.NewGuid();

        var member = Member.Create(groupId, "Test Player", CreatedAt);

        Assert.Equal(groupId, member.GroupId);
    }

    [Fact]
    public void Create_EmptyGroupId_Throws()
    {
        Assert.Throws<ArgumentException>(() => Member.Create(Guid.Empty, "Test Player", CreatedAt));
    }

    [Fact]
    public void Create_BlankDisplayName_Throws()
    {
        Assert.Throws<ArgumentException>(() => Member.Create(Guid.NewGuid(), " ", CreatedAt));
    }
}
