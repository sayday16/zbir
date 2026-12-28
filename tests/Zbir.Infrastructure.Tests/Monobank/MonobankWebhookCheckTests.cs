using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Zbir.Infrastructure.Monobank;

namespace Zbir.Infrastructure.Tests.Monobank;

public sealed class MonobankWebhookCheckTests : IDisposable
{
    private const string JarId = "test-jar";

    private static readonly Uri SiteAddress = new("https://zbir.test");
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly FakeTimeProvider _time = new();
    private readonly MonobankRequestGate _gate;
    private readonly StubMonobankServer _server;
    private readonly HttpClient _monobankHttp;
    private readonly HttpClient _bank;
    private readonly MonobankWebhookListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private int _connections;
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Channel<MonobankWebhookEvent> _received = Channel.CreateUnbounded<MonobankWebhookEvent>();

    public MonobankWebhookCheckTests()
    {
        _gate = new MonobankRequestGate(_time);
        _server = new StubMonobankServer(_time);
        _monobankHttp = new HttpClient(_server) { BaseAddress = new Uri("https://monobank.test/") };
        var address = $"http://localhost:{FindFreePort()}/";
        _listener = new MonobankWebhookListener(address);
        _bank = new HttpClient(new SocketsHttpHandler { ConnectCallback = ConnectAsync })
        {
            BaseAddress = new Uri(address)
        };
    }

    [Fact]
    public async Task RunAsync_JarOperation_ReportsItAndRemovesWebhook()
    {
        _server.RespondWithFile("client-info.json");
        _server.Respond(string.Empty);
        _server.Respond(string.Empty);
        var check = RunAsync();
        await _started.Task.WaitAsync(Timeout);

        Assert.Equal(HttpStatusCode.OK, (await _bank.GetAsync(_listener.Path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, await PostAsync(_listener.Path, OperationJson(JarId, 2000)));
        Assert.Equal(new MonobankWebhookEvent(JarId, 2000), await _received.Reader.ReadAsync().AsTask().WaitAsync(Timeout));
        await _stopping.CancelAsync();
        await check.WaitAsync(Timeout);

        Assert.Equal(
            ["/personal/client-info", "/personal/webhook", "/personal/webhook"],
            _server.Requests.Select(request => request.Path));
        Assert.Equal([$"https://zbir.test{_listener.Path}", ""], _server.Requests.Skip(1).Select(ReadAddress));
    }

    [Theory]
    [InlineData("/monobank-check/guessed", "{}", HttpStatusCode.NotFound)]
    [InlineData(null, "not json", HttpStatusCode.OK)]
    [InlineData(null, "{}", HttpStatusCode.OK)]
    public async Task RunAsync_UnexpectedRequest_IsIgnored(string? path, string body, HttpStatusCode expected)
    {
        _server.RespondWithFile("client-info.json");
        _server.Respond(string.Empty);
        _server.Respond(string.Empty);
        var check = RunAsync();
        await _started.Task.WaitAsync(Timeout);

        Assert.Equal(expected, await PostAsync(path ?? _listener.Path, body));
        await PostAsync(_listener.Path, OperationJson("other", 1));
        Assert.Equal("other", (await _received.Reader.ReadAsync().AsTask().WaitAsync(Timeout)).AccountId);

        await _stopping.CancelAsync();
        await check.WaitAsync(Timeout);
    }

    [Fact]
    public async Task RunAsync_SeveralRequests_KeepsConnection()
    {
        _server.RespondWithFile("client-info.json");
        _server.Respond(string.Empty);
        _server.Respond(string.Empty);
        var check = RunAsync();
        await _started.Task.WaitAsync(Timeout);

        for (var amount = 1; amount <= 5; amount++)
        {
            Assert.Equal(HttpStatusCode.OK, await PostAsync(_listener.Path, OperationJson(JarId, amount)));
        }

        Assert.Equal(1, _connections);
        await _stopping.CancelAsync();
        await check.WaitAsync(Timeout);
    }

    [Theory]
    [InlineData(JarId, "https://other.test/hook")]
    [InlineData("missing", "")]
    public async Task RunAsync_OtherWebhookOrUnknownJar_ChangesNothing(string jarId, string webhook)
    {
        _server.Respond(JsonSerializer.Serialize(new
        {
            webHookUrl = webhook,
            jars = new[] { new { id = JarId, currencyCode = 980, balance = 0 } }
        }));

        await Assert.ThrowsAsync<MonobankException>(() => RunAsync(jarId));

        Assert.Single(_server.Requests);
    }

    [Fact]
    public async Task RunAsync_BankCannotOpenAddress_RemovesWebhookAndFails()
    {
        _server.RespondWithFile("client-info.json");
        _server.Respond(string.Empty, HttpStatusCode.BadRequest);
        _server.Respond(string.Empty);

        await Assert.ThrowsAsync<MonobankException>(() => RunAsync());

        Assert.Equal("", ReadAddress(_server.Requests[^1]));
    }

    public void Dispose()
    {
        _listener.Dispose();
        _bank.Dispose();
        _monobankHttp.Dispose();
        _server.Dispose();
        _gate.Dispose();
        _stopping.Dispose();
    }

    private async Task RunAsync(string jarId = JarId)
    {
        var client = new MonobankClient(
            _monobankHttp,
            _gate,
            Options.Create(new MonobankOptions { Token = "test-token" }),
            _time,
            NullLogger<MonobankClient>.Instance);
        var check = new MonobankWebhookCheck(client, _listener).RunAsync(
            jarId,
            SiteAddress,
            _started.SetResult,
            received => _received.Writer.TryWrite(received),
            _stopping.Token);

        while (!check.IsCompleted)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(1);
        }

        await check;
    }

    private async ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _connections);
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        await socket.ConnectAsync(context.DnsEndPoint, cancellationToken);

        return new NetworkStream(socket, ownsSocket: true);
    }

    private async Task<HttpStatusCode> PostAsync(string path, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await _bank.PostAsync(path, content);

        return response.StatusCode;
    }

    private static string? ReadAddress(ReceivedRequest request) =>
        JsonDocument.Parse(request.Body!).RootElement.GetProperty("webHookUrl").GetString();

    private static string OperationJson(string account, long amount) => JsonSerializer.Serialize(new
    {
        type = "StatementItem",
        data = new { account, statementItem = new { id = "test", time = 1768503600, amount } }
    });

    private static int FindFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
