namespace Zbir.Infrastructure.Monobank;

public sealed class MonobankRequestGate(TimeProvider timeProvider) : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim _queue = new(1, 1);
    private readonly Lock _stateLock = new();
    private long _pauseStartedAt;
    private TimeSpan _pause = TimeSpan.Zero;

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        await _queue.WaitAsync(cancellationToken);

        try
        {
            while (GetRemainingPause() is var remaining && remaining > TimeSpan.Zero)
            {
                await Task.Delay(remaining, timeProvider, cancellationToken);
            }

            Pause(Interval);
        }
        finally
        {
            _queue.Release();
        }
    }

    public void Pause(TimeSpan duration)
    {
        lock (_stateLock)
        {
            if (duration > GetRemainingPause())
            {
                _pauseStartedAt = timeProvider.GetTimestamp();
                _pause = duration;
            }
        }
    }

    public void Dispose() => _queue.Dispose();

    private TimeSpan GetRemainingPause()
    {
        lock (_stateLock)
        {
            return _pause - timeProvider.GetElapsedTime(_pauseStartedAt);
        }
    }
}
