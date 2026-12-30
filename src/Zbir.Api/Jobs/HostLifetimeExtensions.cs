namespace Zbir.Api.Jobs;

internal static class HostLifetimeExtensions
{
    public static async Task WaitUntilStartedAsync(
        this IHostApplicationLifetime lifetime,
        CancellationToken cancellationToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = lifetime.ApplicationStarted.Register(started.SetResult);
        await started.Task.WaitAsync(cancellationToken);
    }
}
