using Microsoft.Extensions.Logging;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Messaging;

public sealed class OutboxDispatcher(
    OutboxSender sender,
    PublishedMessages published,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcher> logger,
    IOutboxQueue? queue = null)
{
    public static readonly TimeSpan QueueTimeout = TimeSpan.FromMinutes(5);

    public async Task DispatchAsync(CancellationToken cancellationToken)
    {
        if (queue is null)
        {
            await sender.SendDueAsync(cancellationToken);
            return;
        }

        await sender.CloseInterruptedAsync(cancellationToken);
        var messages = await sender.FindDueAsync(cancellationToken);
        published.KeepOnly(messages);

        foreach (var message in messages)
        {
            if (published.FindPublishedAt(message) is { } publishedAt)
            {
                await SendForgottenAsync(message, publishedAt, cancellationToken);
            }
            else if (await TryPublishAsync(queue, message, cancellationToken))
            {
                published.Add(message, timeProvider.GetUtcNow());
            }
            else
            {
                await sender.SendDueAsync(cancellationToken);
                return;
            }
        }
    }

    private async Task SendForgottenAsync(
        DueMessage message,
        DateTimeOffset publishedAt,
        CancellationToken cancellationToken)
    {
        if (timeProvider.GetUtcNow() - publishedAt < QueueTimeout)
        {
            return;
        }

        logger.LogWarning("Message {MessageId} is stuck in RabbitMQ and is sent without it", message.Id);
        await sender.SendAsync(message.Id, cancellationToken);
    }

    private async Task<bool> TryPublishAsync(
        IOutboxQueue queue,
        DueMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            await queue.PublishAsync(message.Id, cancellationToken);

            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                "RabbitMQ is unavailable, messages are sent without it: {ErrorType}: {Reason}",
                exception.GetType().Name,
                exception.Message);

            return false;
        }
    }
}
