using Microsoft.AspNetCore.Diagnostics;
using Zbir.Infrastructure.Games;

namespace Zbir.Api.MiniApp;

public sealed class GameExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not GameException gameException)
        {
            return ValueTask.FromResult(false);
        }

        httpContext.Response.StatusCode = gameException.Kind switch
        {
            GameErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            GameErrorKind.NotFound => StatusCodes.Status404NotFound,
            GameErrorKind.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };

        return problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails =
            {
                Status = httpContext.Response.StatusCode,
                Detail = gameException.Detail,
                Extensions = { ["code"] = gameException.Code }
            }
        });
    }
}
