using Microsoft.Extensions.Time.Testing;
using Telegram.Bot;
using Zbir.Api.MiniApp;

namespace Zbir.Api.Tests;

public class InitDataValidatorTests
{
    private const long TelegramUserId = 1001;

    private static readonly DateTimeOffset Now = new(2026, 1, 19, 18, 0, 0, TimeSpan.Zero);

    private readonly InitDataValidator _validator = new(SignedInitData.BotToken, new FakeTimeProvider(Now));

    [Fact]
    public void FindTelegramUserId_SignedByBot_ReturnsUser()
    {
        var initData = SignedInitData.Create(TelegramUserId, Now);

        Assert.NotEmpty(AuthHelpers.ParseValidateData(initData, SignedInitData.BotToken));
        Assert.Equal(TelegramUserId, _validator.FindTelegramUserId(initData));
    }

    [Fact]
    public void FindTelegramUserId_ChangedUser_IsRejected()
    {
        var initData = SignedInitData.Create(TelegramUserId, Now).Replace("1001", "1002");

        Assert.Null(_validator.FindTelegramUserId(initData));
    }

    [Fact]
    public void FindTelegramUserId_SignedByAnotherBot_IsRejected()
    {
        var initData = SignedInitData.Create(TelegramUserId, Now, "2:another-token");

        Assert.Null(_validator.FindTelegramUserId(initData));
    }

    [Fact]
    public void FindTelegramUserId_RepeatedField_IsRejected()
    {
        var initData = SignedInitData.Create(TelegramUserId, Now) + "&user=%7B%22id%22%3A1002%7D";

        Assert.Null(_validator.FindTelegramUserId(initData));
    }

    [Theory]
    [InlineData(24 * 60, true)]
    [InlineData(24 * 60 + 1, false)]
    public void FindTelegramUserId_OldSignature_IsRejectedAfterDay(int ageMinutes, bool isAccepted)
    {
        var initData = SignedInitData.Create(TelegramUserId, Now.AddMinutes(-ageMinutes));

        Assert.Equal(isAccepted, _validator.FindTelegramUserId(initData) is not null);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hash=")]
    [InlineData("hash=%F0%9F%94%A5&user=1")]
    [InlineData("not a query")]
    public void FindTelegramUserId_Garbage_IsRejected(string initData)
    {
        Assert.Null(_validator.FindTelegramUserId(initData));
    }

    [Fact]
    public void FindTelegramUserId_SignedWithoutUser_IsRejected()
    {
        var initData = SignedInitData.Sign(new(StringComparer.Ordinal)
        {
            ["auth_date"] = $"{Now.ToUnixTimeSeconds()}"
        });

        Assert.Null(_validator.FindTelegramUserId(initData));
    }

    [Fact]
    public void FindTelegramUserId_TokenIsNotConfigured_IsRejected()
    {
        var validator = new InitDataValidator(botToken: null, new FakeTimeProvider(Now));

        Assert.False(validator.IsConfigured);
        Assert.Null(validator.FindTelegramUserId(SignedInitData.Create(TelegramUserId, Now)));
    }
}
