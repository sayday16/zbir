using Telegram.Bot;
using Telegram.Bot.Types;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Worker;

public sealed class TelegramUpdatesJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IConfiguration configuration,
    JobHeartbeat heartbeat,
    ILogger<TelegramUpdatesJob> logger)
    : RepeatingJob(scopeFactory, timeProvider, heartbeat, logger, RetryDelay)
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    private static readonly BotCommand[] PrivateCommands =
    [
        new("balance", "Мій борг"),
        new("requests", "Заявки гравців (для організатора)"),
        new("payments", "Нерозібрані платежі (для організатора)")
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
        await ShowMiniAppButtonAsync(bot, cancellationToken);
        logger.LogInformation("The Telegram bot is connected");

        while (true)
        {
            await reader.ReadAsync(cancellationToken);
            Beat();
        }
    }

    private async Task ShowMiniAppButtonAsync(ITelegramBotClient bot, CancellationToken cancellationToken)
    {
        if (configuration["MiniApp:Url"] is not { Length: > 0 } url)
        {
            logger.LogWarning("MiniApp:Url is not set, the bot does not show the Mini App button");
            return;
        }

        await bot.SetChatMenuButton(
            menuButton: new MenuButtonWebApp { Text = "Гра", WebApp = new WebAppInfo(url) },
            cancellationToken: cancellationToken);
    }
}
