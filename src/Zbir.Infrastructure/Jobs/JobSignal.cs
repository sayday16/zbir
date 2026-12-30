using System.Threading.Channels;

namespace Zbir.Infrastructure.Jobs;

public sealed class JobSignal(TimeProvider timeProvider)
{
    private readonly Channel<bool> _signals = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Notify() => _signals.Writer.TryWrite(true);

    public async Task WaitAsync(DateTimeOffset? until, CancellationToken cancellationToken)
    {
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var signal = _signals.Reader.WaitToReadAsync(stopping.Token).AsTask();
        var delay = until is { } time
            ? Task.Delay(LimitDelay(time - timeProvider.GetUtcNow()), timeProvider, stopping.Token)
            : Task.Delay(Timeout.InfiniteTimeSpan, stopping.Token);

        await Task.WhenAny(signal, delay);
        cancellationToken.ThrowIfCancellationRequested();
        await stopping.CancelAsync();
        _signals.Reader.TryRead(out _);
    }

    private static TimeSpan LimitDelay(TimeSpan delay) =>
        TimeSpan.FromTicks(Math.Clamp(delay.Ticks, 0, TimeSpan.TicksPerDay));
}
