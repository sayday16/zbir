using System.Text;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Zbir.Infrastructure.Messaging;

public sealed class RabbitMqOutboxQueue(
    Uri uri,
    ILogger<RabbitMqOutboxQueue> logger,
    string queueName = RabbitMqOutboxQueue.DefaultName) : IOutboxQueue, IAsyncDisposable
{
    public const string DefaultName = "zbir.outbox";

    private static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(10);

    private readonly ConnectionFactory _factory = new()
    {
        Uri = uri,
        AutomaticRecoveryEnabled = false,
        RequestedConnectionTimeout = ConnectionTimeout
    };

    private readonly SemaphoreSlim _publishing = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    public async Task PublishAsync(Guid messageId, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PublishTimeout);
        await _publishing.WaitAsync(timeout.Token);

        try
        {
            var channel = await OpenChannelAsync(timeout.Token);
            await channel.BasicPublishAsync(
                exchange: string.Empty,
                routingKey: queueName,
                mandatory: true,
                basicProperties: new BasicProperties { Persistent = true },
                body: Encoding.UTF8.GetBytes(messageId.ToString()),
                cancellationToken: timeout.Token);
        }
        catch
        {
            await CloseAsync();
            throw;
        }
        finally
        {
            _publishing.Release();
        }
    }

    public async Task ConsumeAsync(
        Func<Guid, CancellationToken, Task> handleAsync,
        CancellationToken cancellationToken)
    {
        await using var connection = await _factory.CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await DeclareQueueAsync(channel, cancellationToken);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken);

        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => ReceiveAsync(channel, delivery, handleAsync, cancellationToken);
        consumer.ShutdownAsync += (_, _) => StopAsync(stopped);
        consumer.UnregisteredAsync += (_, _) => StopAsync(stopped);

        await channel.BasicConsumeAsync(queueName, autoAck: false, consumer, cancellationToken);
        logger.LogInformation("Worker receives messages from RabbitMQ");
        await stopped.Task.WaitAsync(cancellationToken);

        throw new InvalidOperationException("RabbitMQ stopped delivering messages.");
    }

    public async ValueTask DisposeAsync()
    {
        await CloseAsync();
        _publishing.Dispose();
    }

    private static Task StopAsync(TaskCompletionSource stopped)
    {
        stopped.TrySetResult();

        return Task.CompletedTask;
    }

    private async Task ReceiveAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery,
        Func<Guid, CancellationToken, Task> handleAsync,
        CancellationToken cancellationToken)
    {
        var isHandled = false;

        try
        {
            if (Guid.TryParse(Encoding.UTF8.GetString(delivery.Body.Span), out var messageId))
            {
                await handleAsync(messageId, cancellationToken);
                isHandled = true;
            }
            else
            {
                logger.LogWarning("RabbitMQ delivered a message without an id");
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(
                "A message from RabbitMQ is not handled: {ErrorType}: {Reason}",
                exception.GetType().Name,
                exception.Message);
        }

        if (isHandled)
        {
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
        }
        else
        {
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, cancellationToken);
        }
    }

    private async Task<IChannel> OpenChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        await CloseAsync();
        _connection = await _factory.CreateConnectionAsync(cancellationToken);
        _channel = await _connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            cancellationToken);
        await DeclareQueueAsync(_channel, cancellationToken);

        return _channel;
    }

    private Task DeclareQueueAsync(IChannel channel, CancellationToken cancellationToken) =>
        channel.QueueDeclareAsync(
            queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);

    private async Task CloseAsync()
    {
        var connection = _connection;
        _connection = null;
        _channel = null;

        if (connection is null)
        {
            return;
        }

        try
        {
            await connection.DisposeAsync();
        }
        catch (Exception exception)
        {
            logger.LogDebug("RabbitMQ connection is not closed cleanly: {Reason}", exception.Message);
        }
    }
}
