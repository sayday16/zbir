using Microsoft.EntityFrameworkCore;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Worker;

public sealed class PaymentImportJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    JobHeartbeat heartbeat,
    ILogger<PaymentImportJob> logger)
    : RepeatingJob(scopeFactory, timeProvider, heartbeat, logger, Interval)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var now = Time.GetUtcNow();
        var groupIds = await services.GetRequiredService<ZbirDbContext>().JarConnections
            .Where(jar => jar.CountsFrom <= now)
            .Select(jar => jar.GroupId)
            .ToListAsync(cancellationToken);
        var importer = services.GetRequiredService<StatementImporter>();

        foreach (var groupId in groupIds)
        {
            var result = await importer.ImportAsync(groupId, cancellationToken);
            logger.LogInformation(
                "Payments are imported: {Added} added, {Pending} waiting",
                result.Added,
                result.Pending);
        }
    }
}
