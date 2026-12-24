namespace Zbir.Infrastructure.Games;

public sealed record LateAction(Guid MemberId, DateTimeOffset ReceivedAt, RecorderAction Action);
