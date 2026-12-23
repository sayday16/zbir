using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Tests.Telegram;

public class BotCommandTextTests
{
    [Theory]
    [InlineData("/connect abc", "connect", "abc")]
    [InlineData("/connect@zbir_test_bot  abc ", "connect", "abc")]
    [InlineData("/Balance", "balance", "")]
    public void Parse_CommandForThisBot_ReturnsNameAndArgument(string text, string name, string argument)
    {
        Assert.Equal(new BotCommandText(name, argument), BotCommandText.Parse(text, FakeBot.Username));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("hello")]
    [InlineData("/")]
    [InlineData("/poll@other_bot")]
    public void Parse_OtherText_ReturnsNull(string? text)
    {
        Assert.Null(BotCommandText.Parse(text, FakeBot.Username));
    }
}
