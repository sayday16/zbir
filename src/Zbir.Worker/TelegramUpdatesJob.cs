using Telegram.Bot;
using Telegram.Bot.Types;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Worker;

public sealed class TelegramUpdatesJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<TelegramUpdatesJob> logger)
    : RepeatingJob(scopeFactory, timeProvider, logger, RetryDelay)
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    private static readonly BotCommand[] PrivateCommands =
    [
        new("balance", "Мій борг"),
        new("requests", "Заявки гравців (для організатора)")
    ];

    private static readonly BotCommand[] GroupCommands = [new("join", "Приєднатися до групи")];

    private static readonly BotCommand[] GroupAdminCommands =
        [.. GroupCommands, new("poll", "Запустити голосувалку зараз")];

    protected override async Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var bot = services.GetRequiredService<ITelegramBotClient>();
        var reader = services.GetRequiredService<TelegramUpdateReader>();
        await bot.SetMyCommands(
            PrivateCommands,
            new BotCommandScopeAllPrivateChats(),
            cancellationToken: cancellationToken);
        await bot.SetMyCommands(
            GroupCommands,
            new BotCommandScopeAllGroupChats(),
            cancellationToken: cancellationToken);
        await bot.SetMyCommands(
            GroupAdminCommands,
            new BotCommandScopeAllChatAdministrators(),
            cancellationToken: cancellationToken);
        logger.LogInformation("The Telegram bot is connected");

        while (true)
        {
            await reader.ReadAsync(cancellationToken);
        }
    }
}
