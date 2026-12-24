using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;

namespace Zbir.Infrastructure.Telegram;

public sealed class ChatPeopleCounter(
    TimeProvider timeProvider,
    ILogger<ChatPeopleCounter> logger,
    ITelegramBotClient? bot = null)
{
    private const int ThisBot = 1;

    private static readonly TimeSpan Freshness = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(5);

    private readonly ConcurrentDictionary<long, Answer> _answers = [];

    public async Task<int?> FindCountAsync(long chatId, CancellationToken cancellationToken)
    {
        if (bot is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();

        if (_answers.TryGetValue(chatId, out var known) && now - known.ReceivedAt < Freshness)
        {
            return known.Count;
        }

        var count = await AskAsync(bot, chatId, cancellationToken);
        _answers[chatId] = new Answer(count, now);

        return count;
    }

    private async Task<int?> AskAsync(ITelegramBotClient client, long chatId, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(MaxWait);

        try
        {
            return await client.GetChatMemberCount(chatId, timeout.Token) - ThisBot;
        }
        catch (Exception exception) when (
            exception is RequestException or OperationCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Telegram did not return the chat size: {Reason}", exception.Message);

            return null;
        }
    }

    private sealed record Answer(int? Count, DateTimeOffset ReceivedAt);
}
