using Zbir.Infrastructure.Telegram;

namespace Zbir.Worker;

public sealed class VotingMessagesJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    JobHeartbeat heartbeat,
    ILogger<VotingMessagesJob> logger)
    : RepeatingJob(scopeFactory, timeProvider, heartbeat, logger, Interval)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<VotingMessageService>().QueueDueAsync(cancellationToken);
}
