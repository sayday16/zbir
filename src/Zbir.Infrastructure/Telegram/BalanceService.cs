using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Zbir.Domain;
using Zbir.Domain.Ledger;
using Zbir.Domain.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class BalanceService(ZbirDbContext dbContext, BotSender sender, TimeProvider timeProvider)
{
    private static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(15);

    public async Task ShowAsync(long userId, CancellationToken cancellationToken)
    {
        var members = await dbContext.Members.AsNoTracking()
            .Where(member => member.TelegramUserId == userId)
            .OrderBy(member => member.CreatedAt)
            .ToListAsync(cancellationToken);

        if (members.Count == 0)
        {
            await sender.TrySendAsync(
                userId,
                "Тебе ще немає в жодній групі. Натисни «Приєднатися» у своїй групі.",
                cancellationToken);
            return;
        }

        foreach (var member in members)
        {
            var groupName = await dbContext.Groups
                .Where(group => group.Id == member.GroupId)
                .Select(group => group.Name)
                .SingleAsync(cancellationToken);
            var entries = await dbContext.LedgerEntries.AsNoTracking()
                .Where(entry => entry.GroupId == member.GroupId && entry.MemberId == member.Id)
                .ToListAsync(cancellationToken);
            var jar = await dbContext.JarConnections.AsNoTracking()
                .SingleOrDefaultAsync(jar => jar.GroupId == member.GroupId, cancellationToken);

            await sender.TrySendAsync(
                userId,
                $"{groupName}\n{FormatBalance(MemberBalance.CalculateKopecks(member.Id, entries))}\n\n{FormatUpdate(jar)}",
                cancellationToken);
        }
    }

    private string FormatUpdate(JarConnection? jar)
    {
        if (jar is null)
        {
            return "Оплати відмічає організатор.";
        }

        if (jar.LastImportedAt is not { } updatedAt)
        {
            return "Оплати з банки ще не перевірялися.";
        }

        var time = KyivTime.ToLocal(updatedAt).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
        var hint = timeProvider.GetUtcNow() - updatedAt <= FreshFor
            ? "Нова оплата з'являється протягом кількох хвилин."
            : "Оновлення затримується, нова оплата з'явиться пізніше.";

        return $"Оплати оновлено: {time}. {hint}";
    }

    private static string FormatBalance(long kopecks) => kopecks switch
    {
        < 0 => $"Твій борг: {FormatAmount(-kopecks)}",
        0 => "Боргу немає.",
        _ => $"Боргу немає. На балансі: {FormatAmount(kopecks)}"
    };

    private static string FormatAmount(long kopecks) =>
        kopecks % 100 == 0
            ? $"{kopecks / 100} грн"
            : $"{kopecks / 100},{kopecks % 100:00} грн";
}
