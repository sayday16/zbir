using Telegram.Bot;

namespace Zbir.Infrastructure.Telegram;

public sealed class BotProfile(ITelegramBotClient bot)
{
    private string? _username;

    public async Task<string> GetUsernameAsync(CancellationToken cancellationToken) =>
        _username ??= (await bot.GetMe(cancellationToken)).Username
            ?? throw new InvalidOperationException("The bot has no username.");
}
