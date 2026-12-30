using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Zbir.Infrastructure.Telegram;

public sealed class BotSetup(ITelegramBotClient bot, ILogger<BotSetup> logger)
{
    public const string WebhookPath = "/telegram/updates";

    public static readonly UpdateType[] AllowedUpdates =
        [UpdateType.Message, UpdateType.CallbackQuery, UpdateType.PollAnswer];

    private static readonly BotCommand[] PrivateCommands =
    [
        new("balance", "Мій борг"),
        new("requests", "Заявки гравців (для організатора)"),
        new("payments", "Нерозібрані платежі (для організатора)")
    ];

    private static readonly BotCommand[] GroupCommands = [new("join", "Приєднатися до групи")];

    private static readonly BotCommand[] GroupAdminCommands =
        [.. GroupCommands, new("poll", "Запустити голосувалку зараз")];

    public async Task UseLongPollingAsync(string? miniAppUrl, CancellationToken cancellationToken)
    {
        await bot.DeleteWebhook(cancellationToken: cancellationToken);
        await ShowInterfaceAsync(miniAppUrl, cancellationToken);
        logger.LogInformation("The Telegram bot reads updates itself");
    }

    public async Task UseWebhookAsync(Uri siteAddress, WebhookSecret secret, CancellationToken cancellationToken)
    {
        await bot.SetWebhook(
            new Uri(siteAddress, WebhookPath).AbsoluteUri,
            maxConnections: 1,
            allowedUpdates: AllowedUpdates,
            secretToken: secret.Value,
            cancellationToken: cancellationToken);
        await ShowInterfaceAsync(siteAddress.AbsoluteUri, cancellationToken);
        logger.LogInformation("The Telegram bot receives updates through the webhook");
    }

    private async Task ShowInterfaceAsync(string? miniAppUrl, CancellationToken cancellationToken)
    {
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

        if (string.IsNullOrWhiteSpace(miniAppUrl))
        {
            logger.LogWarning("MiniApp:Url is not set, the bot does not show the Mini App button");
            return;
        }

        await bot.SetChatMenuButton(
            menuButton: new MenuButtonWebApp { Text = "Гра", WebApp = new WebAppInfo(miniAppUrl) },
            cancellationToken: cancellationToken);
    }
}
