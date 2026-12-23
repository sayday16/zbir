using Microsoft.Extensions.Time.Testing;
using Zbir.Infrastructure.Monobank;

namespace Zbir.Infrastructure.Tests.Monobank;

public sealed class MonobankRequestGateTests : IDisposable
{
    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

    private readonly FakeTimeProvider _time = new();
    private readonly MonobankRequestGate _gate;

    public MonobankRequestGateTests() => _gate = new MonobankRequestGate(_time);

    [Fact]
    public void WaitAsync_FirstRequest_PassesImmediately()
    {
        Assert.True(_gate.WaitAsync(CancellationToken.None).IsCompletedSuccessfully);
    }

    [Fact]
    public async Task WaitAsync_SecondRequest_WaitsForFullInterval()
    {
        await _gate.WaitAsync(CancellationToken.None);

        var second = _gate.WaitAsync(CancellationToken.None);
        _time.Advance(MonobankRequestGate.Interval - OneSecond);
        Assert.False(second.IsCompleted);

        _time.Advance(OneSecond);
        await second;
    }

    [Fact]
    public async Task WaitAsync_ConcurrentRequests_PassOnePerInterval()
    {
        await _gate.WaitAsync(CancellationToken.None);

        var second = _gate.WaitAsync(CancellationToken.None);
        var third = _gate.WaitAsync(CancellationToken.None);
        _time.Advance(MonobankRequestGate.Interval);
        await second;
        Assert.False(third.IsCompleted);
    }

    [Fact]
    public async Task Pause_LongerThanInterval_DelaysNextRequest()
    {
        await _gate.WaitAsync(CancellationToken.None);
        _gate.Pause(MonobankRequestGate.Interval * 2);

        var second = _gate.WaitAsync(CancellationToken.None);
        _time.Advance(MonobankRequestGate.Interval * 2 - OneSecond);
        Assert.False(second.IsCompleted);

        _time.Advance(OneSecond);
        await second;
    }

    [Fact]
    public async Task Pause_ShorterThanRemaining_KeepsLongerPause()
    {
        await _gate.WaitAsync(CancellationToken.None);
        _gate.Pause(OneSecond);

        var second = _gate.WaitAsync(CancellationToken.None);
        _time.Advance(MonobankRequestGate.Interval - OneSecond);

        Assert.False(second.IsCompleted);
    }

    [Fact]
    public async Task WaitAsync_CancelledWhileWaiting_DoesNotBlockNextRequest()
    {
        await _gate.WaitAsync(CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        var cancelled = _gate.WaitAsync(cancellation.Token);

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);

        var next = _gate.WaitAsync(CancellationToken.None);
        _time.Advance(MonobankRequestGate.Interval);
        await next;
    }

    public void Dispose() => _gate.Dispose();
}
