namespace Zbir.Infrastructure.Payments;

public sealed class PaymentException(string message) : Exception(message);
