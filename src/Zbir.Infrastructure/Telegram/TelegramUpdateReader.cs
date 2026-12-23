using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Zbir.Infrastructure.Telegram;

public sealed class TelegramUpdateReader(
    ITelegramBotClient bot,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<TelegramUpdateReader> logger)
{
    private const int LongPollingSeconds = 30;

    private static readonly TimeSpan DatabaseRetryDelay = TimeSpan.FromSeconds(5);
    private static readonly UpdateType[] AllowedUpdates =
        [UpdateType.Message, UpdateType.CallbackQuery, UpdateType.PollAnswer];

    private int? _nextUpdateId;

    public async Task ReadAsync(CancellationToken cancellationToken)
    {
        var updates = await bot.GetUpdates(
            _nextUpdateId,
            timeout: LongPollingSeconds,
            allowedUpdates: AllowedUpdates,
            cancellationToken: cancellationToken);

        foreach (var update in updates)
        {
            await HandleAsync(update, cancellationToken);
            _nextUpdateId = update.Id + 1;
        }
    }

    private async Task HandleAsync(Update update, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<TelegramUpdateHandler>()
                    .HandleAsync(update, cancellationToken);
                return;
            }
            catch (Exception exception) when (IsDatabaseUnavailable(exception))
            {
                logger.LogWarning("The database is unavailable, update {UpdateId} will be retried", update.Id);
                await Task.Delay(DatabaseRetryDelay, timeProvider, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Update {UpdateId} is skipped", update.Id);
                return;
            }
        }
    }

    private static bool IsDatabaseUnavailable(Exception exception) =>
        exception is NpgsqlException { IsTransient: true }
        || exception.InnerException is { } innerException && IsDatabaseUnavailable(innerException);
}
