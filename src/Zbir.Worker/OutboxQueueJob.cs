using Zbir.Infrastructure.Messaging;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Worker;

public sealed class OutboxQueueJob(
    RabbitMqOutboxQueue queue,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    JobHeartbeat heartbeat,
    ILogger<OutboxQueueJob> logger)
    : RepeatingJob(scopeFactory, timeProvider, heartbeat, logger, ReconnectDelay)
{
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(15);

    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;

    protected override Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        queue.ConsumeAsync(SendAsync, cancellationToken);

    private async Task SendAsync(Guid messageId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OutboxSender>().SendAsync(messageId, cancellationToken);
    }
}
