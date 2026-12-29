using Zbir.Infrastructure.Telegram;

namespace Zbir.Worker;

public sealed class MonthlyTopJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    JobHeartbeat heartbeat,
    ILogger<MonthlyTopJob> logger)
    : RepeatingJob(scopeFactory, timeProvider, heartbeat, logger, Interval)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<MonthlyTopService>().QueueDueAsync(cancellationToken);
}
