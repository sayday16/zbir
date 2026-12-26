namespace Zbir.Infrastructure.Messaging;

public interface IOutboxQueue
{
    Task PublishAsync(Guid messageId, CancellationToken cancellationToken);
}
