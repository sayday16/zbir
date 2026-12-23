using Zbir.Domain.Groups;

namespace Zbir.Infrastructure.Payments;

public sealed record MemberAccount(Member Member, long BalanceKopecks);
