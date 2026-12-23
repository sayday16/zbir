using System.Globalization;
using System.Text;
using Zbir.Infrastructure.Monobank;

namespace Zbir.Worker;

public static class MonobankCommand
{
    private const int DefaultDays = 31;
    private const int MaxDays = 366;

    private const string Usage = """
        Usage:
          monobank jars
          monobank statement <jarId> [days]
        """;

    public static async Task<int> RunAsync(MonobankClient client, string[] args)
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

    private static string FormatAmount(long amount) => (amount / 100m).ToString("0.00", CultureInfo.InvariantCulture);
}
