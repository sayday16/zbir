namespace Zbir.Infrastructure.Payments;

public sealed record ImportResult(int Added, int Credited, int Pending, int Ignored, int OnHold);
