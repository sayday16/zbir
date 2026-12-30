using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class TelegramUpdateReader(
    ITelegramBotClient bot,
    TelegramUpdateReceiver receiver,
    TimeProvider timeProvider,
    ILogger<TelegramUpdateReader> logger)
{
    private const int LongPollingSeconds = 30;

    private static readonly TimeSpan DatabaseRetryDelay = TimeSpan.FromSeconds(5);

    private int? _nextUpdateId;

    public async Task ReadAsync(CancellationToken cancellationToken)
    {
        var updates = await bot.GetUpdates(
            _nextUpdateId,
            timeout: LongPollingSeconds,
            allowedUpdates: BotSetup.AllowedUpdates,
            cancellationToken: cancellationToken);

        foreach (var update in updates)
        {
            await ReceiveAsync(update, cancellationToken);
            _nextUpdateId = update.Id + 1;
        }
    }

    private async Task ReceiveAsync(Update update, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await receiver.ReceiveAsync(update, cancellationToken);
                return;
            }
            catch (Exception exception) when (DatabaseFailure.IsTemporary(exception))
            {
                logger.LogWarning("The database is unavailable, update {UpdateId} will be retried", update.Id);
                await Task.Delay(DatabaseRetryDelay, timeProvider, cancellationToken);
            }
        }
    }
}
