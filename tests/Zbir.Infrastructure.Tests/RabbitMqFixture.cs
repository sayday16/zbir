using Microsoft.Extensions.Logging.Abstractions;
using Testcontainers.RabbitMq;
using Zbir.Infrastructure.Messaging;

namespace Zbir.Infrastructure.Tests;

public sealed class RabbitMqFixture : IAsyncLifetime
{
    private readonly RabbitMqContainer _container =
        new RabbitMqBuilder("rabbitmq:4.4.2-management-alpine").Build();

    public Uri Uri => new(_container.GetConnectionString());

    public static string NewQueueName() => $"test-{Guid.NewGuid()}";

    public RabbitMqOutboxQueue CreateQueue(string queueName) =>
        new(Uri, NullLogger<RabbitMqOutboxQueue>.Instance, queueName);

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}
