using System.Net;

namespace Zbir.Infrastructure.Monobank;

public sealed class MonobankException(
    string message,
    HttpStatusCode? statusCode = null,
    Exception? innerException = null) : Exception(message, innerException)
{
    public HttpStatusCode? StatusCode { get; } = statusCode;
}
