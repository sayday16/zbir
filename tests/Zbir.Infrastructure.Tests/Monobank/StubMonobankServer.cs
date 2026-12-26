using System.Net;
using System.Text;

namespace Zbir.Infrastructure.Tests.Monobank;

internal sealed class StubMonobankServer(TimeProvider timeProvider) : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _responses = new();

    public List<ReceivedRequest> Requests { get; } = [];

    public void RespondWithFile(string fileName, HttpStatusCode statusCode = HttpStatusCode.OK, string? retryAfter = null) =>
        Respond(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Monobank", "Responses", fileName)),
            statusCode,
            retryAfter);

    public void Respond(string body, HttpStatusCode statusCode = HttpStatusCode.OK, string? retryAfter = null) =>
        _responses.Enqueue(() =>
        {
            var response = new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };

            if (retryAfter is not null)
            {
                response.Headers.Add("Retry-After", retryAfter);
            }

            return response;
        });

    public void Fail(Exception exception) => _responses.Enqueue(() => throw exception);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Requests.Add(new ReceivedRequest(
            request.RequestUri!.AbsolutePath,
            request.Headers.GetValues("X-Token").Single(),
            timeProvider.GetUtcNow(),
            request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));

        return _responses.Dequeue()();
    }
}

internal sealed record ReceivedRequest(string Path, string Token, DateTimeOffset ReceivedAt, string? Body);
