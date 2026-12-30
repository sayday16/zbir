namespace Zbir.Infrastructure.Telegram;

public sealed class HandledUpdate
{
    public required int Id { get; init; }

    public required DateTimeOffset HandledAt { get; init; }
}
