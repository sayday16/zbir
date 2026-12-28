using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Zbir.Infrastructure.Monobank;

namespace Zbir.Worker;

public static class MonobankCommand
{
    private const int DefaultDays = 31;
    private const int MaxDays = 366;

    private const string WebhookCheckAddress = "http://+:8081/";

    private static readonly TimeSpan WebhookCheckLifetime = TimeSpan.FromMinutes(30);

    private const string Usage = """
        Usage:
          monobank jars
          monobank statement <jarId> [days]
          monobank webhook-check <jarId>
        """;

    public static async Task<int> RunAsync(MonobankClient client, string[] args, string? siteAddress)
    {
        Console.OutputEncoding = Encoding.UTF8;

        try
        {
            switch (args)
            {
                case ["jars"]:
                    await PrintJarsAsync(client);
                    return 0;
                case ["statement", var jarId]:
                    await PrintStatementAsync(client, jarId, DefaultDays);
                    return 0;
                case ["statement", var jarId, var daysText]
                    when int.TryParse(daysText, CultureInfo.InvariantCulture, out var days) && days is > 0 and <= MaxDays:
                    await PrintStatementAsync(client, jarId, days);
                    return 0;
                case ["webhook-check", var jarId]:
                    return await CheckWebhookAsync(client, jarId, siteAddress);
                default:
                    Console.Error.WriteLine(Usage);
                    return 2;
            }
        }
        catch (MonobankException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Cancelled.");
            return 1;
        }
    }

    private static async Task PrintJarsAsync(MonobankClient client)
    {
        foreach (var jar in await client.GetJarsAsync())
        {
            Console.WriteLine($"{jar.Id} | {jar.Title} | {FormatAmount(jar.Balance)} | currency {jar.CurrencyCode}");
        }
    }

    private static async Task PrintStatementAsync(MonobankClient client, string jarId, int days)
    {
        var to = DateTimeOffset.UtcNow;
        var count = 0;

        await foreach (var transaction in client.GetJarStatementAsync(jarId, to.AddDays(-days), to))
        {
            count++;
            Console.WriteLine(
                $"{transaction.Time.ToLocalTime():yyyy-MM-dd HH:mm:ss} | {FormatAmount(transaction.Amount)}"
                + $" | currency {transaction.CurrencyCode} | hold {transaction.Hold}"
                + $" | description: {transaction.Description} | comment: {transaction.Comment}");
        }

        Console.WriteLine($"Transactions: {count}");
    }

    private static async Task<int> CheckWebhookAsync(MonobankClient client, string jarId, string? siteAddress)
    {
        if (!Uri.TryCreate(siteAddress, UriKind.Absolute, out var site) || site.Scheme != Uri.UriSchemeHttps)
        {
            Console.Error.WriteLine("MiniApp:Url must be an HTTPS address.");
            return 1;
        }

        using var stopping = new CancellationTokenSource(WebhookCheckLifetime);
        using var interrupted = StopOn(PosixSignal.SIGINT, stopping);
        using var terminated = StopOn(PosixSignal.SIGTERM, stopping);
        using var disconnected = StopOn(PosixSignal.SIGHUP, stopping);
        using var listener = new MonobankWebhookListener(WebhookCheckAddress);
        Console.WriteLine("Setting the webhook takes about a minute.");

        await new MonobankWebhookCheck(client, listener).RunAsync(
            jarId,
            site,
            () => Console.WriteLine(
                $"Top up the jar now. Press Ctrl+C to finish, or wait {WebhookCheckLifetime.TotalMinutes} minutes."),
            received => Console.WriteLine(received.AccountId == jarId
                ? $"The jar: {FormatAmount(received.Amount)}"
                : "Another account"),
            stopping.Token);
        Console.WriteLine("The webhook is removed.");

        return 0;
    }

    private static PosixSignalRegistration StopOn(PosixSignal signal, CancellationTokenSource stopping) =>
        PosixSignalRegistration.Create(signal, context =>
        {
            context.Cancel = true;
            Console.WriteLine("Removing the webhook takes up to a minute.");
            stopping.Cancel();
        });

    private static string FormatAmount(long amount) => (amount / 100m).ToString("0.00", CultureInfo.InvariantCulture);
}
