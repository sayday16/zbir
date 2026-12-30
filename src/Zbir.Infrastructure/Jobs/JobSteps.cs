using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Zbir.Infrastructure.Jobs;

public sealed class JobSteps(IServiceScopeFactory scopeFactory, ILogger<JobSteps> logger)
{
    public async Task<bool> TryAsync<TService>(
        Func<TService, Task> run,
        CancellationToken cancellationToken)
        where TService : notnull
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await run(scope.ServiceProvider.GetRequiredService<TService>());

            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(
                "{Service} failed and will run again: {ErrorType}: {Reason}",
                typeof(TService).Name,
                exception.GetType().Name,
                exception.Message);

            return false;
        }
    }
}
