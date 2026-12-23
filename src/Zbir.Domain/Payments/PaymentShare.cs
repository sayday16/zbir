using Zbir.Domain.Groups;

namespace Zbir.Domain.Payments;

public sealed record PaymentShare(Member Member, long Kopecks);
