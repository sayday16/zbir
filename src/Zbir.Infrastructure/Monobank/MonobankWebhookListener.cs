using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Zbir.Infrastructure.Monobank;

public sealed class MonobankWebhookListener : IDisposable
{
    public const string PathPrefix = "/monobank-check/";
    public const int MaxBodyBytes = 64 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpListener _listener = new();

    public MonobankWebhookListener(string address)
    {
        _listener.Prefixes.Add(address);
        _listener.Start();
    }

    public string Path { get; } = PathPrefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    public async IAsyncEnumerable<MonobankWebhookEvent> ListenAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            var context = await _listener.GetContextAsync().WaitAsync(cancellationToken);
            var received = await AnswerAsync(context, cancellationToken);

            if (received is not null)
            {
                yield return received;
            }
        }
    }

    public void Dispose() => _listener.Close();

    private async Task<MonobankWebhookEvent?> AnswerAsync(
        HttpListenerContext context,
        CancellationToken cancellationToken)
    {
        var response = context.Response;

        try
        {
            if (context.Request.Url?.AbsolutePath != Path)
            {
                response.StatusCode = (int)HttpStatusCode.NotFound;
                return null;
            }

            response.StatusCode = (int)HttpStatusCode.OK;

            return context.Request.HttpMethod == HttpMethod.Post.Method
                ? await ReadEventAsync(context.Request, cancellationToken)
                : null;
        }
        finally
        {
            response.Close();
        }
    }

    private static async Task<MonobankWebhookEvent?> ReadEventAsync(
        HttpListenerRequest request,
        CancellationToken cancellationToken)
    {
        if (request.ContentLength64 is < 0 or > MaxBodyBytes)
        {
            return null;
        }

        try
        {
            var body = await JsonSerializer.DeserializeAsync<WebhookResponse>(
                request.InputStream,
                JsonOptions,
                cancellationToken);

            return body?.Data is { Account: { } account, StatementItem: { } item }
                ? new MonobankWebhookEvent(account, item.Amount)
                : null;
        }
        catch (Exception exception) when (exception is JsonException or HttpListenerException or IOException)
        {
            return null;
        }
    }
}
