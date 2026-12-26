using System.Collections.Concurrent;

namespace Zbir.Infrastructure.Messaging;

public sealed class PublishedMessages
{
    private readonly ConcurrentDictionary<DueMessage, DateTimeOffset> _publishedAt = [];

    public DateTimeOffset? FindPublishedAt(DueMessage message) =>
        _publishedAt.TryGetValue(message, out var publishedAt) ? publishedAt : null;

    public void Add(DueMessage message, DateTimeOffset publishedAt) => _publishedAt[message] = publishedAt;

    public void KeepOnly(IReadOnlyCollection<DueMessage> messages)
    {
        foreach (var message in _publishedAt.Keys.Except(messages))
        {
            _publishedAt.TryRemove(message, out _);
        }
    }
}
