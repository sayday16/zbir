using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Zbir.Infrastructure.Monobank;

namespace Zbir.Infrastructure.Tests.Monobank;

public sealed class MonobankClientTests : IDisposable
{
    private const string JarId = "test-jar";
    private const string Token = "test-token";

    private static readonly DateTimeOffset To = DateTimeOffset.FromUnixTimeSeconds(1768504000);
    private static readonly DateTimeOffset From = To.AddDays(-1);

    private readonly FakeTimeProvider _time = new(To);
    private readonly MonobankRequestGate _gate;
    private readonly StubMonobankServer _server;
    private readonly HttpClient _httpClient;

    public MonobankClientTests()
    {
        _gate = new MonobankRequestGate(_time);
        _server = new StubMonobankServer(_time);
        _httpClient = new HttpClient(_server) { BaseAddress = new Uri("https://monobank.test/") };
    }

    [Fact]
    public async Task GetJarsAsync_SavedResponse_ReturnsJars()
    {
        _server.RespondWithFile("client-info.json");

        var jars = await CreateClient().GetJarsAsync();

        Assert.Equal(
            [new MonobankJar(JarId, "На футзал", 980, 4000, "https://send.monobank.ua/jar/test-send-id")],
            jars);
        var request = Assert.Single(_server.Requests);
        Assert.Equal("/personal/client-info", request.Path);
        Assert.Equal(Token, request.Token);
    }

    [Fact]
    public async Task GetJarStatementAsync_SavedResponse_ReturnsTransactionsInKopiykas()
    {
        _server.RespondWithFile("statement.json");

        var transactions = await ReadStatementAsync(From, To);

        Assert.Equal(
            [
                new MonobankTransaction(
                    "test-transaction-2",
                    DateTimeOffset.FromUnixTimeSeconds(1768503600),
                    2000,
                    980,
                    "Від: Богдан Вигаданий",
                    "За гру",
                    false),
                new MonobankTransaction(
                    "test-transaction-1",
                    DateTimeOffset.FromUnixTimeSeconds(1768500000),
                    2000,
                    980,
                    "Від: Андрій Тестовий",
                    null,
                    true)
            ],
            transactions);
        Assert.Equal(StatementPath(From, To), Assert.Single(_server.Requests).Path);
    }

    [Fact]
    public async Task GetJarStatementAsync_LongPeriod_SplitsIntoWindowsWithoutGapsOrDuplicates()
    {
        var from = To - MonobankClient.MaxStatementPeriod - TimeSpan.FromDays(1);
        var boundary = To - MonobankClient.MaxStatementPeriod;
        _server.Respond(StatementJson(("newest", To), ("boundary", boundary)));
        _server.Respond(StatementJson(("boundary", boundary), ("oldest", from)));

        var transactions = await ReadStatementAsync(from, To);

        Assert.Equal(["newest", "boundary", "oldest"], transactions.Select(transaction => transaction.Id));
        Assert.Equal(
            [StatementPath(boundary, To), StatementPath(from, boundary)],
            _server.Requests.Select(request => request.Path));
        AssertPauseBetweenRequests(MonobankRequestGate.Interval);
    }

    [Fact]
    public async Task GetJarStatementAsync_FullPage_ContinuesFromOldestWithoutDuplicates()
    {
        var firstPage = Enumerable.Range(0, MonobankClient.MaxPageSize)
            .Select(index => ($"transaction-{index}", To.AddSeconds(-index)))
            .ToArray();
        var oldest = firstPage[^1];
        _server.Respond(StatementJson(firstPage));
        _server.Respond(StatementJson(oldest, ("last", oldest.Item2.AddSeconds(-1))));

        var transactions = await ReadStatementAsync(From, To);

        Assert.Equal(MonobankClient.MaxPageSize + 1, transactions.Count);
        Assert.Equal(transactions.Count, transactions.Select(transaction => transaction.Id).Distinct().Count());
        Assert.Equal(StatementPath(From, oldest.Item2), _server.Requests[1].Path);
    }

    [Fact]
    public async Task GetJarStatementAsync_FullPageWithinOneSecond_FailsInsteadOfLosingTransactions()
    {
        var page = Enumerable.Range(0, MonobankClient.MaxPageSize)
            .Select(index => ($"transaction-{index}", To))
            .ToArray();
        _server.Respond(StatementJson(page));

        await Assert.ThrowsAsync<MonobankException>(() => ReadStatementAsync(From, To));
    }

    [Fact]
    public void GetJarStatementAsync_FromAfterTo_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => { CreateClient().GetJarStatementAsync(JarId, To, From); });
    }

    [Fact]
    public async Task GetJarStatementAsync_TooManyRequests_RetriesAfterInterval()
    {
        _server.RespondWithFile("too-many-requests.json", HttpStatusCode.TooManyRequests);
        _server.RespondWithFile("statement.json");

        var transactions = await ReadStatementAsync(From, To);

        Assert.Equal(2, transactions.Count);
        AssertPauseBetweenRequests(MonobankRequestGate.Interval);
    }

    [Theory]
    [InlineData("180")]
    [InlineData("date")]
    public async Task GetJarStatementAsync_RetryAfterHeader_WaitsAsAsked(string retryAfter)
    {
        var delay = TimeSpan.FromSeconds(180);
        var header = retryAfter == "date" ? To.Add(delay).ToString("R") : retryAfter;
        _server.RespondWithFile("too-many-requests.json", HttpStatusCode.TooManyRequests, header);
        _server.RespondWithFile("statement.json");

        await ReadStatementAsync(From, To);

        AssertPauseBetweenRequests(delay);
    }

    [Fact]
    public async Task GetJarStatementAsync_TooLongRetryAfter_FailsWithoutWaiting()
    {
        _server.RespondWithFile("too-many-requests.json", HttpStatusCode.TooManyRequests, "86400");

        var exception = await Assert.ThrowsAsync<MonobankException>(() => ReadStatementAsync(From, To));

        Assert.Equal(HttpStatusCode.TooManyRequests, exception.StatusCode);
        Assert.Single(_server.Requests);
    }

    [Fact]
    public async Task GetJarStatementAsync_AlwaysTooManyRequests_StopsAfterMaxAttempts()
    {
        for (var attempt = 0; attempt < MonobankClient.MaxAttempts; attempt++)
        {
            _server.RespondWithFile("too-many-requests.json", HttpStatusCode.TooManyRequests);
        }

        var exception = await Assert.ThrowsAsync<MonobankException>(() => ReadStatementAsync(From, To));

        Assert.Equal(HttpStatusCode.TooManyRequests, exception.StatusCode);
        Assert.Equal(MonobankClient.MaxAttempts, _server.Requests.Count);
        AssertPauseBetweenRequests(MonobankRequestGate.Interval);
    }

    [Fact]
    public async Task GetJarStatementAsync_ServerErrorNetworkErrorThenSuccess_Retries()
    {
        _server.Respond("", HttpStatusCode.BadGateway);
        _server.Fail(new HttpRequestException("Connection lost"));
        _server.RespondWithFile("statement.json");

        Assert.Equal(2, (await ReadStatementAsync(From, To)).Count);
        AssertPauseBetweenRequests(MonobankRequestGate.Interval);
    }

    [Fact]
    public async Task GetJarStatementAsync_Timeout_Retries()
    {
        _server.Fail(new TaskCanceledException("Timeout", new TimeoutException()));
        _server.RespondWithFile("statement.json");

        Assert.Equal(2, (await ReadStatementAsync(From, To)).Count);
    }

    [Fact]
    public async Task GetJarStatementAsync_CancelledWhileWaitingForRetry_SendsNothingMore()
    {
        _server.RespondWithFile("too-many-requests.json", HttpStatusCode.TooManyRequests);
        using var cancellation = new CancellationTokenSource();
        var statement = CreateClient()
            .GetJarStatementAsync(JarId, From, To, cancellation.Token)
            .ToListAsync()
            .AsTask();

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => statement);
        Assert.Single(_server.Requests);
    }

    [Fact]
    public async Task GetJarsAsync_UnknownToken_FailsOnceWithoutLeakingToken()
    {
        _server.RespondWithFile("unknown-token.json", HttpStatusCode.Forbidden);

        var exception = await Assert.ThrowsAsync<MonobankException>(() => CreateClient().GetJarsAsync());

        Assert.Equal(HttpStatusCode.Forbidden, exception.StatusCode);
        Assert.DoesNotContain(Token, exception.ToString());
        Assert.Single(_server.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("secret\nvalue")]
    [InlineData("секрет")]
    public async Task GetJarsAsync_MissingOrMalformedToken_FailsWithoutRequestOrLeak(string? token)
    {
        var exception = await Assert.ThrowsAsync<MonobankException>(() => CreateClient(token).GetJarsAsync());

        Assert.Empty(_server.Requests);

        if (!string.IsNullOrWhiteSpace(token))
        {
            Assert.DoesNotContain(token, exception.ToString());
        }
    }

    [Theory]
    [InlineData("<html></html>")]
    [InlineData("null")]
    [InlineData("""[{"time":1768503600,"amount":2000,"currencyCode":980}]""")]
    [InlineData("""[{"id":null,"time":1768503600,"amount":2000,"currencyCode":980}]""")]
    [InlineData("""[{"id":"test","time":1768503600,"amount":20.5,"currencyCode":980}]""")]
    public async Task GetJarStatementAsync_UnexpectedBody_Fails(string body)
    {
        _server.Respond(body);

        await Assert.ThrowsAsync<MonobankException>(() => ReadStatementAsync(From, To));
    }

    public void Dispose()
    {
        _httpClient.Dispose();
        _server.Dispose();
        _gate.Dispose();
    }

    private MonobankClient CreateClient(string? token = Token) =>
        new(
            _httpClient,
            _gate,
            Options.Create(new MonobankOptions { Token = token }),
            _time,
            NullLogger<MonobankClient>.Instance);

    private async Task<List<MonobankTransaction>> ReadStatementAsync(DateTimeOffset from, DateTimeOffset to)
    {
        var statement = CreateClient().GetJarStatementAsync(JarId, from, to).ToListAsync().AsTask();

        while (!statement.IsCompleted)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            await Task.Yield();
        }

        return await statement;
    }

    private void AssertPauseBetweenRequests(TimeSpan minimum)
    {
        Assert.True(_server.Requests.Count > 1);
        Assert.All(
            _server.Requests.Zip(_server.Requests.Skip(1)),
            pair => Assert.True(pair.Second.ReceivedAt - pair.First.ReceivedAt >= minimum));
    }

    private static string StatementPath(DateTimeOffset from, DateTimeOffset to) =>
        $"/personal/statement/{JarId}/{from.ToUnixTimeSeconds()}/{to.ToUnixTimeSeconds()}";

    private static string StatementJson(params (string Id, DateTimeOffset Time)[] items) =>
        JsonSerializer.Serialize(items.Select(item => new
        {
            id = item.Id,
            time = item.Time.ToUnixTimeSeconds(),
            amount = 2000,
            currencyCode = 980
        }));
}
