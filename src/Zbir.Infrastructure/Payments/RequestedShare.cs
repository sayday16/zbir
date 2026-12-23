namespace Zbir.Infrastructure.Payments;

public sealed record RequestedShare(Guid MemberId, long? Kopecks = null);
