namespace Zbir.Domain.Payments;

public sealed record PayerMatch(Guid? MemberId, IReadOnlyList<Guid> SuggestedMemberIds);
