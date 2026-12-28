namespace Zbir.Worker;

public abstract class RepeatingJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    JobHeartbeat heartbeat,
    ILogger logger,
    TimeSpan interval) : BackgroundService
{
    protected TimeProvider Time { get; } = timeProvider;

    protected void Beat() => heartbeat.Beat(GetType().Name);

    protected abstract Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await RunOnceAsync(scope.ServiceProvider, stoppingToken);
                Beat();
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(
                    "{Job} failed and will run again: {ErrorType}: {Reason}",
                    GetType().Name,
                    exception.GetType().Name,
                    exception.Message);
            }

            await Task.Delay(interval, Time, stoppingToken);
        }
    }
}
