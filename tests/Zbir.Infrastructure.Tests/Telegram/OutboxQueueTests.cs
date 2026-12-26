using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;
using Telegram.Bot.Exceptions;
using Zbir.Domain.Outbox;
using Zbir.Infrastructure.Messaging;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Tests.Telegram;

[Collection(RabbitMqCollection.Name)]
public sealed class OutboxQueueTests(PostgresFixture postgres, RabbitMqFixture rabbitMq)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly TelegramScenario _scenario = new(postgres);
    private readonly string _queueName = RabbitMqFixture.NewQueueName();
    private readonly long _playerId = TelegramScenario.NewTelegramId();
    private RabbitMqOutboxQueue? _queue;

    private RabbitMqOutboxQueue Queue => _queue ??= rabbitMq.CreateQueue(_queueName);

    [Fact]
    public async Task Dispatch_DueMessage_PublishesOnlyItsIdOnce()
    {
        var messageId = await AddMessageAsync();

        await DispatchAsync();
        await DispatchAsync();

        Assert.Equal([messageId.ToString()], await ReadBodiesAsync());
        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task Consume_SameMessageDeliveredTwice_SendsOnce()
    {
        var messageId = await AddMessageAsync();
        await PublishAsync(messageId, messageId);

        await ConsumeAsync(count: 2);

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(OutboxStatus.Sent, await LoadStatusAsync());
    }

    [Fact]
    public async Task Consume_UnknownResultDeliveredAgain_DoesNotRepeat()
    {
        var messageId = await AddMessageAsync();
        _scenario.Bot.MessageFailures[_playerId] = new RequestException("Timed out", new TaskCanceledException());
        await PublishAsync(messageId);
        await ConsumeAsync(count: 1);
        _scenario.Bot.MessageFailures.Clear();
        _scenario.Time.Advance(TimeSpan.FromHours(1));
        await PublishAsync(messageId);

        await ConsumeAsync(count: 1);
        await DispatchAsync();

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(OutboxStatus.Unconfirmed, await LoadStatusAsync());
    }

    [Fact]
    public async Task Consume_ProcessStoppedWhileSending_GetsMessageAgainButDoesNotRepeat()
    {
        var messageId = await AddMessageAsync();
        await PublishAsync(messageId);
        await StopWhileSendingAsync();

        await ConsumeAsync(count: 1);
        Assert.Equal(OutboxStatus.Sending, await LoadStatusAsync());
        _scenario.Time.Advance(OutboxMessage.SendingTimeout);
        await DispatchAsync();

        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(OutboxStatus.Unconfirmed, await LoadStatusAsync());
    }

    [Fact]
    public async Task Consume_MessageWithoutId_ContinuesWithNext()
    {
        var messageId = await AddMessageAsync();
        await DispatchAsync();
        await ReadBodiesAsync();
        await PublishTextAsync("not an id");
        await PublishAsync(messageId);

        await ConsumeAsync(count: 1);

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task Consume_FailedHandling_ContinuesWithNext()
    {
        var failedId = Guid.NewGuid();
        var nextId = Guid.NewGuid();
        await PublishAsync(failedId, nextId);
        var received = new List<Guid>();

        await ConsumeAsync(count: 2, (messageId, _) =>
        {
            received.Add(messageId);

            return messageId == failedId
                ? Task.FromException(new InvalidOperationException("Test failure"))
                : Task.CompletedTask;
        });

        Assert.Equal([failedId, nextId], received);
    }

    [Fact]
    public async Task Dispatch_RabbitMqUnavailable_SendsFromDatabaseOnce()
    {
        await AddMessageAsync();
        await using var unavailable = new RabbitMqOutboxQueue(
            new Uri("amqp://127.0.0.1:1"),
            NullLogger<RabbitMqOutboxQueue>.Instance);

        await DispatchAsync(unavailable);
        await DispatchAsync(unavailable);

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        Assert.Equal(OutboxStatus.Sent, await LoadStatusAsync());
    }

    [Fact]
    public async Task Dispatch_MessageStuckInQueue_SendsFromDatabaseAndIgnoresLateDelivery()
    {
        await AddMessageAsync();
        await DispatchAsync();
        _scenario.Time.Advance(OutboxDispatcher.QueueTimeout - TimeSpan.FromSeconds(1));
        await DispatchAsync();
        Assert.Empty(_scenario.Bot.TextsTo(_playerId));
        _scenario.Time.Advance(TimeSpan.FromSeconds(1));

        await DispatchAsync();
        Assert.Single(_scenario.Bot.TextsTo(_playerId));
        await ConsumeAsync(count: 1);

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    [Fact]
    public async Task Dispatch_AfterRestart_PublishesAgainButSendsOnce()
    {
        await AddMessageAsync();
        await DispatchAsync();
        _scenario.Services.GetRequiredService<PublishedMessages>().KeepOnly([]);
        await DispatchAsync();

        await ConsumeAsync(count: 2);

        Assert.Single(_scenario.Bot.TextsTo(_playerId));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_queue is not null)
        {
            await _queue.DisposeAsync();
        }

        await _scenario.DisposeAsync();
    }

    private async Task<Guid> AddMessageAsync()
    {
        await _scenario.ConnectAsync();
        var message = OutboxMessage.Create(
            _scenario.Group.Id,
            OutboxKind.JoinResult,
            _playerId,
            "Text",
            _scenario.Time.GetUtcNow());
        await _scenario.SaveAsync(message);

        return message.Id;
    }

    private async Task DispatchAsync(IOutboxQueue? queue = null)
    {
        await using var scope = _scenario.Services.CreateAsyncScope();
        await ActivatorUtilities.CreateInstance<OutboxDispatcher>(scope.ServiceProvider, queue ?? Queue)
            .DispatchAsync(CancellationToken.None);
    }

    private async Task PublishAsync(params Guid[] messageIds)
    {
        foreach (var messageId in messageIds)
        {
            await Queue.PublishAsync(messageId, CancellationToken.None);
        }
    }

    private Task ConsumeAsync(int count) => ConsumeAsync(count, async (messageId, cancellationToken) =>
    {
        await using var scope = _scenario.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OutboxSender>().SendAsync(messageId, cancellationToken);
    });

    private async Task ConsumeAsync(int count, Func<Guid, CancellationToken, Task> handleAsync)
    {
        using var stopping = new CancellationTokenSource(Timeout);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var consuming = Queue.ConsumeAsync(
            async (messageId, cancellationToken) =>
            {
                try
                {
                    await handleAsync(messageId, cancellationToken);
                }
                finally
                {
                    if (--count == 0)
                    {
                        finished.SetResult();
                    }
                }
            },
            stopping.Token);

        await await Task.WhenAny(finished.Task, consuming);
        await stopping.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => consuming);
    }

    private async Task StopWhileSendingAsync()
    {
        using var stopping = new CancellationTokenSource(Timeout);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var consuming = Queue.ConsumeAsync(
            async (messageId, cancellationToken) =>
            {
                await using var dbContext = postgres.CreateContext();
                var message = await dbContext.OutboxMessages.SingleAsync(
                    message => message.Id == messageId,
                    cancellationToken);
                message.StartAttempt(_scenario.Time.GetUtcNow());
                await dbContext.SaveChangesAsync(cancellationToken);
                started.SetResult();
                await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
            },
            stopping.Token);

        await await Task.WhenAny(started.Task, consuming);
        await stopping.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => consuming);
    }

    private async Task PublishTextAsync(string text)
    {
        await using var connection = await new ConnectionFactory { Uri = rabbitMq.Uri }.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true));
        await channel.BasicPublishAsync(string.Empty, _queueName, Encoding.UTF8.GetBytes(text));
    }

    private async Task<List<string>> ReadBodiesAsync()
    {
        await using var connection = await new ConnectionFactory { Uri = rabbitMq.Uri }.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        var bodies = new List<string>();

        while (await channel.BasicGetAsync(_queueName, autoAck: true) is { } delivery)
        {
            bodies.Add(Encoding.UTF8.GetString(delivery.Body.Span));
        }

        return bodies;
    }

    private async Task<OutboxStatus> LoadStatusAsync() =>
        (await _scenario.LoadOutboxAsync()).Single(message => message.Kind == OutboxKind.JoinResult).Status;
}
