using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Games;
using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;
using Zbir.Domain.Payments;
using Zbir.Infrastructure.Monobank;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Worker;

public sealed class PaymentsCommand(
    ZbirDbContext dbContext,
    AttendanceService attendance,
    PaymentService payments,
    StatementImporter importer,
    TimeProvider timeProvider)
{
    private const string Once = "--once";

    private const string Usage = """
        Usage:
          payments groups
          payments group-add <name>
          payments member-add <groupId> <full name>
          payments game-price <groupId> <amount>
          payments name-match <groupId> on|off
          payments jar-connect <groupId> <jarId> <ownerMemberId> <yyyy-MM-dd>
          payments game-add <groupId> <yyyy-MM-ddTHH:mm>
          payments attend <gameId> <memberId>...
          payments unattend <gameId> <memberId>
          payments import <groupId>
          payments waiting <groupId>
          payments operations <groupId>
          payments assign <transactionId> <memberId> [--once]
          payments assign <transactionId> <memberId>=<amount>...
          payments ignore <transactionId>
          payments cash <groupId> <memberId> <amount>
          payments cash-undo <entryId>
          payments balances <groupId>
        """;

    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    public async Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        try
        {
            return await ExecuteAsync(args);
        }
        catch (FormatException)
        {
            Console.Error.WriteLine("A value has a wrong format.");
            Console.Error.WriteLine(Usage);
            return 2;
        }
        catch (Exception exception) when (exception
            is PaymentException or MonobankException or ArgumentException or InvalidOperationException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
        catch (DbUpdateException exception)
        {
            Console.Error.WriteLine(exception.InnerException?.Message ?? exception.Message);
            return 1;
        }
    }

    private async Task<int> ExecuteAsync(string[] args)
    {
        switch (args)
        {
            case ["groups"]:
                await PrintGroupsAsync();
                break;
            case ["group-add", var name]:
                var group = Group.Create(name, timeProvider.GetUtcNow());
                await SaveAsync(group);
                Console.WriteLine($"Group: {group.Id}");
                break;
            case ["member-add", var groupId, var name]:
                var member = Member.Create(Guid.Parse(groupId), name, timeProvider.GetUtcNow());
                await SaveAsync(member);
                Console.WriteLine($"Member: {member.Id}");
                break;
            case ["game-price", var groupId, var amount]:
                (await FindGroupAsync(groupId)).SetGamePrice(ParseKopecks(amount));
                await dbContext.SaveChangesAsync();
                Console.WriteLine("Game price is saved.");
                break;
            case ["name-match", var groupId, "on" or "off"]:
                (await FindGroupAsync(groupId)).SetFullNameMatching(args[2] == "on");
                await dbContext.SaveChangesAsync();
                Console.WriteLine($"Full name matching is {args[2]}.");
                break;
            case ["jar-connect", var groupId, var jarId, var ownerId, var date]:
                await ConnectJarAsync(Guid.Parse(groupId), jarId, Guid.Parse(ownerId), date);
                Console.WriteLine($"Payments are counted from {date}.");
                break;
            case ["game-add", var groupId, var startsAt]:
                var game = Game.Create(
                    Guid.Parse(groupId),
                    ParseKyivTime(startsAt, "yyyy-MM-ddTHH:mm"),
                    timeProvider.GetUtcNow());
                await SaveAsync(game);
                Console.WriteLine($"Game: {game.Id}");
                break;
            case ["attend", var gameId, _, ..]:
                var charged = await attendance.ConfirmAsync(Guid.Parse(gameId), [.. args[2..].Select(Guid.Parse)]);
                Console.WriteLine($"Charged members: {charged}");
                break;
            case ["unattend", var gameId, var memberId]:
                var isReversed = await attendance.RevokeAsync(Guid.Parse(gameId), Guid.Parse(memberId));
                Console.WriteLine(isReversed ? "Charge is reversed." : "There was no charge.");
                break;
            case ["import", var groupId]:
                var result = await importer.ImportAsync(Guid.Parse(groupId));
                Console.WriteLine(
                    $"Added: {result.Added}, credited: {result.Credited}, waiting: {result.Pending},"
                    + $" ignored: {result.Ignored}, on hold: {result.OnHold}");
                break;
            case ["waiting", var groupId]:
                await PrintWaitingAsync(Guid.Parse(groupId));
                break;
            case ["operations", var groupId]:
                await PrintOperationsAsync(Guid.Parse(groupId));
                break;
            case ["assign", var transactionId, _, ..] when args[2] != Once:
                await payments.AssignAsync(
                    Guid.Parse(transactionId),
                    [.. args[2..].Where(argument => argument != Once).Select(ParseShare)],
                    remembersPayer: !args.Contains(Once));
                Console.WriteLine("Payment is assigned.");
                break;
            case ["ignore", var transactionId]:
                await payments.IgnoreAsync(Guid.Parse(transactionId));
                Console.WriteLine("Payment is ignored.");
                break;
            case ["cash", var groupId, var memberId, var amount]:
                var entryId = await payments.AddCashAsync(
                    Guid.Parse(groupId),
                    Guid.Parse(memberId),
                    ParseKopecks(amount));
                Console.WriteLine($"Cash payment: {entryId}");
                break;
            case ["cash-undo", var cashId]:
                await payments.UndoCashAsync(Guid.Parse(cashId));
                Console.WriteLine("Cash payment is undone.");
                break;
            case ["balances", var groupId]:
                foreach (var account in await payments.GetAccountsAsync(Guid.Parse(groupId)))
                {
                    Console.WriteLine(
                        $"{account.Member.Id} | {account.Member.DisplayName} | {FormatAmount(account.BalanceKopecks)}");
                }

                break;
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }

        return 0;
    }

    private async Task PrintGroupsAsync()
    {
        foreach (var group in await dbContext.Groups.AsNoTracking().OrderBy(group => group.CreatedAt).ToListAsync())
        {
            Console.WriteLine(
                $"{group.Id} | {group.Name} | game {FormatAmount(group.GamePriceKopecks)}"
                + $" | full name matching {(group.CreditsFullNameMatch ? "on" : "off")}");
        }
    }

    private async Task PrintWaitingAsync(Guid groupId)
    {
        var waiting = await payments.GetWaitingAsync(groupId);

        foreach (var payment in waiting)
        {
            Console.WriteLine(FormatTransaction(payment.Transaction));

            foreach (var member in payment.SuggestedMembers)
            {
                Console.WriteLine($"  maybe {member.Id} | {member.DisplayName}");
            }
        }

        Console.WriteLine($"Waiting payments: {waiting.Count}");
    }

    private async Task PrintOperationsAsync(Guid groupId)
    {
        var members = await dbContext.Members.AsNoTracking()
            .Where(member => member.GroupId == groupId)
            .ToDictionaryAsync(member => member.Id);
        var entries = await dbContext.LedgerEntries.AsNoTracking()
            .Where(entry => entry.GroupId == groupId && entry.BankTransactionId != null)
            .ToListAsync();
        var creditsByTransaction = LedgerHistory.GetActive(entries).ToLookup(entry => entry.BankTransactionId);

        foreach (var transaction in await dbContext.BankTransactions.AsNoTracking()
            .Where(transaction => transaction.GroupId == groupId)
            .OrderBy(transaction => transaction.OccurredAt)
            .ToListAsync())
        {
            Console.WriteLine($"{FormatTransaction(transaction)} | {transaction.Status}");

            foreach (var credit in creditsByTransaction[transaction.Id])
            {
                Console.WriteLine($"  {members[credit.MemberId].DisplayName} | {FormatAmount(credit.AmountKopecks)}");
            }
        }
    }

    private async Task ConnectJarAsync(Guid groupId, string jarId, Guid ownerId, string date)
    {
        var owner = await dbContext.Members
            .SingleOrDefaultAsync(member => member.GroupId == groupId && member.Id == ownerId)
            ?? throw new PaymentException("Member is not found in this group.");

        await SaveAsync(JarConnection.Create(jarId, owner, ParseKyivTime(date, "yyyy-MM-dd")));
    }

    private async Task<Group> FindGroupAsync(string groupId)
    {
        var id = Guid.Parse(groupId);

        return await dbContext.Groups.SingleOrDefaultAsync(group => group.Id == id)
            ?? throw new PaymentException("Group is not found.");
    }

    private async Task SaveAsync(object entity)
    {
        dbContext.Add(entity);
        await dbContext.SaveChangesAsync();
    }

    private static RequestedShare ParseShare(string text) =>
        text.Split('=') switch
        {
            [var memberId] => new RequestedShare(Guid.Parse(memberId)),
            [var memberId, var amount] => new RequestedShare(Guid.Parse(memberId), ParseKopecks(amount)),
            _ => throw new FormatException()
        };

    private static long ParseKopecks(string text)
    {
        var kopecks = decimal.Parse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture) * 100;

        return kopecks == decimal.Truncate(kopecks) && kopecks <= long.MaxValue
            ? (long)kopecks
            : throw new FormatException();
    }

    private static DateTimeOffset ParseKyivTime(string text, string format)
    {
        var localTime = DateTime.ParseExact(text, format, CultureInfo.InvariantCulture);

        return new DateTimeOffset(localTime, Kyiv.GetUtcOffset(localTime));
    }

    private static string FormatTransaction(BankTransaction transaction) =>
        $"{transaction.Id} | {TimeZoneInfo.ConvertTime(transaction.OccurredAt, Kyiv):yyyy-MM-dd HH:mm:ss}"
        + $" | {FormatAmount(transaction.AmountKopecks)}"
        + $" | description: {transaction.Description} | comment: {transaction.Comment}";

    private static string FormatAmount(long kopecks) => (kopecks / 100m).ToString("0.00", CultureInfo.InvariantCulture);
}
