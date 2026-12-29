using Telegram.Bot.Exceptions;

namespace Zbir.Infrastructure.Telegram;

internal static class DeliveryFailure
{
    private const int FirstServerError = 500;

    public static bool IsNotDelivered(RequestException exception) => exception switch
    {
        ApiRequestException apiException => apiException.ErrorCode < FirstServerError,
        { InnerException: HttpRequestException httpException } => httpException.HttpRequestError
            is HttpRequestError.NameResolutionError
            or HttpRequestError.ConnectionError
            or HttpRequestError.SecureConnectionError,
        _ => false
    };

    public static TimeSpan? FindRequestedDelay(RequestException exception) =>
        (exception as ApiRequestException)?.Parameters?.RetryAfter is { } seconds
            ? TimeSpan.FromSeconds(seconds)
            : null;

    public static long? FindNewChat(RequestException exception) =>
        (exception as ApiRequestException)?.Parameters?.MigrateToChatId;

    public static bool IsRecipientUnavailable(RequestException exception) =>
        exception is ApiRequestException { ErrorCode: 400 or 403 };
}
