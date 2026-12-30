using Zbir.Infrastructure.Jobs;

namespace Zbir.Api.Jobs;

internal sealed class DueJobRunner(IDueJob job, JobSignal signal) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var nextRunAt = await job.RunAsync(stoppingToken);
            await signal.WaitAsync(nextRunAt, stoppingToken);
        }
    }
}
