using Microsoft.EntityFrameworkCore;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Jobs;

public sealed class DuePaymentsJob(
    JobSteps steps,
    JobSignals signals,
    TimeProvider timeProvider,
    PaymentRefresher? refresher = null) : IDueJob
{
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);

    public async Task<DateTimeOffset?> RunAsync(CancellationToken cancellationToken)
    {
        var isImported = await steps.TryAsync<ZbirDbContext>(
            dbContext => ImportAsync(dbContext, cancellationToken),
            cancellationToken);
        var isReminded = await steps.TryAsync<ReminderService>(
            reminders => reminders.QueueDueAsync(cancellationToken),
            cancellationToken);
        signals.Messages.Notify();

        return isImported && isReminded ? null : timeProvider.GetUtcNow() + RetryDelay;
    }

    private async Task ImportAsync(ZbirDbContext dbContext, CancellationToken cancellationToken)
    {
        if (refresher is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var groupIds = await dbContext.JarConnections
            .Where(jar => jar.CountsFrom <= now)
            .Select(jar => jar.GroupId)
            .ToListAsync(cancellationToken);
        var isEveryGroupFresh = true;

        foreach (var groupId in groupIds)
        {
            isEveryGroupFresh &= await refresher.RefreshAsync(groupId, cancellationToken);
        }

        if (!isEveryGroupFresh)
        {
            throw new PaymentException("Payments are not imported.");
        }
    }
}
