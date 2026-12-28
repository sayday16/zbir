using Zbir.Infrastructure.Messaging;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Worker;

public sealed class OutboxJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    JobHeartbeat heartbeat,
    ILogger<OutboxJob> logger)
    : RepeatingJob(scopeFactory, timeProvider, heartbeat, logger, Interval)
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await services.GetRequiredService<OutboxDispatcher>().DispatchAsync(cancellationToken);
        await services.GetRequiredService<ReminderReportService>().CompleteRoundsAsync(cancellationToken);
    }
}
