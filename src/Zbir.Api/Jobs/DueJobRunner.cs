using Zbir.Infrastructure.Jobs;

namespace Zbir.Api.Jobs;

internal sealed class DueJobRunner(
    IDueJob job,
    JobSignal signal,
    IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await lifetime.WaitUntilStartedAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var nextRunAt = await job.RunAsync(stoppingToken);
            await signal.WaitAsync(nextRunAt, stoppingToken);
        }
    }
}
