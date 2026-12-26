using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Zbir.Infrastructure.Messaging;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Tests.Telegram;

internal sealed class OutboxQueueRunner(RabbitMqOutboxQueue queue, IServiceScopeFactory scopeFactory)
    : IOutboxQueue, IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly CancellationTokenSource _stopping = new();
    private Task _consuming = Task.CompletedTask;
    private int _publishedCount;
    private int _handledCount;
    private bool _isDisposed;

    public void Start() => _consuming = queue.ConsumeAsync(HandleAsync, _stopping.Token);

    public async Task PublishAsync(Guid messageId, CancellationToken cancellationToken)
    {
        await queue.PublishAsync(messageId, cancellationToken);
        Interlocked.Increment(ref _publishedCount);
    }

    public async Task WaitUntilHandledAsync()
    {
        var elapsed = Stopwatch.StartNew();

        while (Volatile.Read(ref _handledCount) < Volatile.Read(ref _publishedCount))
        {
            if (_consuming.IsCompleted)
            {
                await _consuming;
            }

            Assert.True(elapsed.Elapsed < Timeout, "Messages from RabbitMQ are not handled in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(5));
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        await _stopping.CancelAsync();
        await _consuming.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await queue.DisposeAsync();
        _stopping.Dispose();
    }

    private async Task HandleAsync(Guid messageId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<OutboxSender>().SendAsync(messageId, cancellationToken);
        }
        finally
        {
            Interlocked.Increment(ref _handledCount);
        }
    }
}
