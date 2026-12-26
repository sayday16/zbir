using Zbir.Infrastructure.Telegram;

namespace Zbir.Worker;

public sealed class GamePollsJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    JobHeartbeat heartbeat,
    ILogger<GamePollsJob> logger)
    : RepeatingJob(scopeFactory, timeProvider, heartbeat, logger, Interval)
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<PollService>().SendDueAsync(cancellationToken);
}
