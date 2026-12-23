using Zbir.Domain.Groups;
using Zbir.Domain.Payments;

namespace Zbir.Infrastructure.Payments;

public sealed record WaitingPayment(BankTransaction Transaction, IReadOnlyList<Member> SuggestedMembers);
