using Zbir.Domain.Groups;
using Zbir.Domain.Joining;

namespace Zbir.Domain.Tests.Joining;

public class JoinRequestTests
{
    private const long TelegramUserId = 1001;

    private static readonly DateTimeOffset Now = new(2026, 1, 18, 13, 0, 0, TimeSpan.Zero);

    private readonly JoinRequest _request = JoinRequest.Create(Guid.NewGuid(), TelegramUserId, Now);

    [Theory]
    [InlineData("Андрій")]
    [InlineData("   ")]
    [InlineData("🔥 🔥")]
    [InlineData("Андрій 123")]
    [InlineData("Настя К")]
    [InlineData("Н Тестова")]
    [InlineData("Настя Щ")]
    [InlineData("Настя К'")]
    public void TrySetFullName_NotFullName_IsRejected(string name)
    {
        Assert.False(_request.TrySetFullName(name));
        Assert.Null(_request.FullName);
    }

    [Fact]
    public void Approve_UnknownName_CreatesLinkedMember()
    {
        Assert.True(_request.TrySetFullName("  Андрій Тестовий "));
        _request.ConfirmName();

        var member = _request.Approve(existingMember: null, Now);

        Assert.Equal("Андрій Тестовий", member.DisplayName);
        Assert.Equal(TelegramUserId, member.TelegramUserId);
        Assert.Equal(_request.GroupId, member.GroupId);
    }

    [Fact]
    public void Approve_NameNotConfirmed_Throws()
    {
        _request.TrySetFullName("Андрій Тестовий");

        Assert.False(_request.IsSubmitted);
        Assert.Throws<InvalidOperationException>(() => _request.Approve(existingMember: null, Now));
    }

    [Fact]
    public void ConfirmName_NameCleared_Throws()
    {
        _request.TrySetFullName("Андрій Тестовий");
        _request.ClearName();

        Assert.Throws<InvalidOperationException>(_request.ConfirmName);
    }

    [Fact]
    public void FindUnlinkedMember_SameNameInLatin_ReturnsMember()
    {
        var member = Member.Create(_request.GroupId, "Testovyi Andrii", Now);
        _request.TrySetFullName("Андрій Тестовий");

        Assert.Same(member, _request.FindUnlinkedMember([member]));
    }

    [Fact]
    public void FindUnlinkedMember_TwoSameNames_ReturnsNobody()
    {
        _request.TrySetFullName("Андрій Тестовий");

        Assert.Null(_request.FindUnlinkedMember(
        [
            Member.Create(_request.GroupId, "Андрій Тестовий", Now),
            Member.Create(_request.GroupId, "Андрій Тестовий", Now)
        ]));
    }

    [Fact]
    public void FindUnlinkedMember_LinkedOrForeignMember_ReturnsNobody()
    {
        var linked = Member.Create(_request.GroupId, "Андрій Тестовий", Now);
        linked.LinkTelegram(TelegramUserId + 1);
        var foreign = Member.Create(Guid.NewGuid(), "Андрій Тестовий", Now);
        _request.TrySetFullName("Андрій Тестовий");
        _request.ConfirmName();

        Assert.Null(_request.FindUnlinkedMember([linked, foreign]));
        Assert.Throws<InvalidOperationException>(() => _request.Approve(linked, Now));
        Assert.Throws<ArgumentException>(() => _request.Approve(foreign, Now));
    }
}
