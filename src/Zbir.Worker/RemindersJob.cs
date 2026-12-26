using Zbir.Infrastructure.Telegram;

namespace Zbir.Worker;

public sealed class RemindersJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    JobHeartbeat heartbeat,
    ILogger<RemindersJob> logger)
    : RepeatingJob(scopeFactory, timeProvider, heartbeat, logger, Interval)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<ReminderService>().QueueDueAsync(cancellationToken);
}
