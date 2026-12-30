using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Payments;

public sealed class PaymentRefresher(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<PaymentRefresher> logger) : IDisposable
{
    public static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(5);

    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, Task<bool>> _running = [];

    public Task<bool> RefreshAsync(Guid groupId, CancellationToken cancellationToken) =>
        FindOrStart(groupId).WaitAsync(cancellationToken);

    public async Task<bool> TryRefreshAsync(Guid groupId, TimeSpan longestWait, CancellationToken cancellationToken)
    {
        try
        {
            return await FindOrStart(groupId).WaitAsync(longestWait, timeProvider, cancellationToken);
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }

    private Task<bool> FindOrStart(Guid groupId)
    {
        lock (_lock)
        {
            if (!_running.TryGetValue(groupId, out var running) || running.IsCompleted)
            {
                var cancellationToken = _stopping.Token;
                running = Task.Run(() => ImportAsync(groupId, cancellationToken), cancellationToken);
                _running[groupId] = running;
            }

            return running;
        }
    }

    private async Task<bool> ImportAsync(Guid groupId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var now = timeProvider.GetUtcNow();
            var freshSince = now - FreshFor;
            var isDue = await scope.ServiceProvider.GetRequiredService<ZbirDbContext>().JarConnections.AnyAsync(
                jar => jar.GroupId == groupId
                    && jar.CountsFrom <= now
                    && (jar.LastImportedAt == null || jar.LastImportedAt < freshSince),
                cancellationToken);

            if (isDue)
            {
                var result = await scope.ServiceProvider.GetRequiredService<StatementImporter>()
                    .ImportAsync(groupId, cancellationToken);
                logger.LogInformation(
                    "Payments are imported: {Added} added, {Pending} waiting",
                    result.Added,
                    result.Pending);
            }

            return true;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Payments are not imported: {ErrorType}: {Reason}",
                exception.GetType().Name,
                exception.Message);

            return false;
        }
    }
}
