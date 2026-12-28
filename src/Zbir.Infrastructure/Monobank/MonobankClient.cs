using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Zbir.Infrastructure.Monobank;

public sealed class MonobankClient(
    HttpClient httpClient,
    MonobankRequestGate gate,
    IOptions<MonobankOptions> options,
    TimeProvider timeProvider,
    ILogger<MonobankClient> logger)
{
    public const int MaxAttempts = 3;
    public const int MaxPageSize = 500;

    private const string PaymentAddress = "https://send.monobank.ua/";

    public static readonly TimeSpan MaxStatementPeriod = TimeSpan.FromDays(31);
    public static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(10);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true
    };

    public async Task<IReadOnlyList<MonobankJar>> GetJarsAsync(CancellationToken cancellationToken = default)
    {
        var clientInfo = await GetClientInfoAsync(cancellationToken);

        return [.. (clientInfo.Jars ?? []).Select(jar =>
            new MonobankJar(
                jar.Id,
                jar.Title ?? string.Empty,
                jar.CurrencyCode,
                jar.Balance,
                string.IsNullOrWhiteSpace(jar.SendId) ? null : PaymentAddress + jar.SendId))];
    }

    public async Task EnsureWebhookIsFreeAsync(string jarId, CancellationToken cancellationToken = default)
    {
        var clientInfo = await GetClientInfoAsync(cancellationToken);

        if ((clientInfo.Jars ?? []).All(jar => jar.Id != jarId))
        {
            throw new MonobankException("The jar is not found.");
        }

        if (!string.IsNullOrEmpty(clientInfo.WebHookUrl))
        {
            throw new MonobankException("Another webhook is already set for this token. It is not changed.");
        }
    }

    public Task SetWebhookAsync(Uri address, CancellationToken cancellationToken = default) =>
        SendWebhookAsync(address.AbsoluteUri, cancellationToken);

    public Task RemoveWebhookAsync(CancellationToken cancellationToken = default) =>
        SendWebhookAsync(string.Empty, cancellationToken);

    public IAsyncEnumerable<MonobankTransaction> GetJarStatementAsync(
        string jarId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jarId);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(from, to);

        return ReadStatementAsync(jarId, from.ToUnixTimeSeconds(), to.ToUnixTimeSeconds(), cancellationToken);
    }

    private async IAsyncEnumerable<MonobankTransaction> ReadStatementAsync(
        string jarId,
        long from,
        long to,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var seenIds = new HashSet<string>();
        var windowTo = to;

        while (true)
        {
            var windowFrom = Math.Max(from, windowTo - (long)MaxStatementPeriod.TotalSeconds);

            await foreach (var item in ReadWindowAsync(jarId, windowFrom, windowTo, cancellationToken))
            {
                if (seenIds.Add(item.Id))
                {
                    yield return ToTransaction(item);
                }
            }

            if (windowFrom == from)
            {
                yield break;
            }

            windowTo = windowFrom;
        }
    }

    private async IAsyncEnumerable<StatementItemResponse> ReadWindowAsync(
        string jarId,
        long from,
        long to,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var pageTo = to;

        while (true)
        {
            var path = $"personal/statement/{Uri.EscapeDataString(jarId)}/{from}/{pageTo}";
            var page = await GetAsync<List<StatementItemResponse>>(path, cancellationToken);

            foreach (var item in page)
            {
                yield return item;
            }

            if (page.Count < MaxPageSize)
            {
                yield break;
            }

            var oldestTime = page.Min(item => item.Time);

            if (oldestTime >= pageTo)
            {
                throw new MonobankException("Monobank statement page cannot be continued without losing transactions.");
            }

            pageTo = oldestTime;
        }
    }

    private Task<ClientInfoResponse> GetClientInfoAsync(CancellationToken cancellationToken) =>
        GetAsync<ClientInfoResponse>("personal/client-info", cancellationToken);

    private Task<bool> SendWebhookAsync(string address, CancellationToken cancellationToken) =>
        SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, "personal/webhook")
            {
                Content = JsonContent.Create(new WebhookRequest(address))
            },
            _ => Task.FromResult(true),
            cancellationToken);

    private Task<T> GetAsync<T>(string path, CancellationToken cancellationToken) =>
        SendAsync(
            () => new HttpRequestMessage(HttpMethod.Get, path),
            response => ReadAsync<T>(response, cancellationToken),
            cancellationToken);

    private async Task<T> SendAsync<T>(
        Func<HttpRequestMessage> createRequest,
        Func<HttpResponseMessage, Task<T>> readAsync,
        CancellationToken cancellationToken)
    {
        var token = GetToken();

        for (var attempt = 1; ; attempt++)
        {
            await gate.WaitAsync(cancellationToken);
            HttpStatusCode? statusCode = null;
            Exception? networkError = null;

            try
            {
                using var request = createRequest();
                request.Headers.Add("X-Token", token);
                using var response = await httpClient.SendAsync(request, cancellationToken);
                gate.Pause(MonobankRequestGate.Interval);

                if (response.IsSuccessStatusCode)
                {
                    return await readAsync(response);
                }

                statusCode = response.StatusCode;

                if (!IsTransient(response.StatusCode))
                {
                    throw new MonobankException($"Monobank rejected the request with status {(int)statusCode}.", statusCode);
                }

                PauseForRetryAfter(response);
            }
            catch (Exception exception) when (IsNetworkError(exception, cancellationToken))
            {
                gate.Pause(MonobankRequestGate.Interval);
                networkError = exception;
            }

            var reason = statusCode is { } code ? $"status {(int)code}" : "a network error";

            if (attempt == MaxAttempts)
            {
                throw new MonobankException(
                    $"Monobank request failed after {MaxAttempts} attempts with {reason}.",
                    statusCode,
                    networkError);
            }

            logger.LogWarning(
                "Monobank request failed with {Reason}, attempt {Attempt} of {MaxAttempts}, waiting before retry",
                reason,
                attempt,
                MaxAttempts);
        }
    }

    private string GetToken()
    {
        var token = options.Value.Token?.Trim();

        if (string.IsNullOrEmpty(token))
        {
            throw new MonobankException("Monobank token 'Monobank:Token' is not configured.");
        }

        if (!token.All(char.IsAscii) || token.Any(char.IsControl))
        {
            throw new MonobankException("Monobank token 'Monobank:Token' has invalid characters.");
        }

        return token;
    }

    private void PauseForRetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        var delay = retryAfter?.Delta ?? retryAfter?.Date - timeProvider.GetUtcNow();

        if (delay > MaxRetryDelay)
        {
            throw new MonobankException(
                $"Monobank asked to wait longer than {MaxRetryDelay.TotalMinutes} minutes.",
                response.StatusCode);
        }

        gate.Pause(delay ?? MonobankRequestGate.Interval);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken)
                ?? throw new MonobankException("Monobank returned an empty response.", response.StatusCode);
        }
        catch (JsonException exception)
        {
            throw new MonobankException("Monobank returned an unexpected response.", response.StatusCode, exception);
        }
    }

    private static bool IsTransient(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout
        || (int)statusCode >= 500;

    private static bool IsNetworkError(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException
        || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private static MonobankTransaction ToTransaction(StatementItemResponse item) =>
        new(
            item.Id,
            DateTimeOffset.FromUnixTimeSeconds(item.Time),
            item.Amount,
            item.CurrencyCode,
            item.Description,
            item.Comment,
            item.Hold);
}
