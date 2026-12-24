using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class GroupChatService(ZbirDbContext dbContext, BotSender sender, TimeProvider timeProvider)
{
    public async Task ConnectAsync(Message message, string code, CancellationToken cancellationToken)
    {
        if (message.Chat.Type is not (ChatType.Group or ChatType.Supergroup))
        {
            await sender.TrySendAsync(message.Chat.Id, "Напиши цю команду в груповому чаті.", cancellationToken);
            return;
        }

        if (message.SenderChat is not null || message.From is not { IsBot: false } organizer)
        {
            await sender.TrySendAsync(
                message.Chat.Id,
                "Не бачу, хто пише. Вимкни анонімність адміністратора й повтори команду.",
                cancellationToken);
            return;
        }

        var group = await dbContext.Groups
            .SingleOrDefaultAsync(group => group.ConnectionCode == code, cancellationToken);
        var isChatTaken = await dbContext.Groups.AnyAsync(
            other => other.TelegramChatId == message.Chat.Id && other.ConnectionCode != code,
            cancellationToken);

        if (isChatTaken)
        {
            await sender.TrySendAsync(message.Chat.Id, "Цей чат уже підключено.", cancellationToken);
            return;
        }

        if (group is null || !group.TryConnectChat(code, message.Chat.Id, organizer.Id, timeProvider.GetUtcNow()))
        {
            await sender.TrySendAsync(
                message.Chat.Id,
                "Код не підходить або застарів. Створи новий.",
                cancellationToken);
            return;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await sender.TrySendAsync(
            message.Chat.Id,
            "Групу підключено. Кожен гравець, і організатор теж, має один раз натиснути кнопку"
            + " і написати боту ім'я та прізвище.",
            cancellationToken,
            await sender.CreateJoinButtonAsync(group.Id, cancellationToken));
    }

    public async Task ShowJoinButtonAsync(Message message, CancellationToken cancellationToken)
    {
        var group = await dbContext.Groups.AsNoTracking()
            .SingleOrDefaultAsync(group => group.TelegramChatId == message.Chat.Id, cancellationToken);

        if (group is null)
        {
            await sender.TrySendAsync(
                message.Chat.Id,
                "Напиши цю команду в чаті підключеної групи.",
                cancellationToken);
            return;
        }

        await sender.TrySendAsync(
            message.Chat.Id,
            "Ще не в списку? Натисни кнопку й напиши боту ім'я та прізвище.",
            cancellationToken,
            await sender.CreateJoinButtonAsync(group.Id, cancellationToken));
    }

    public async Task MoveAsync(long oldChatId, long newChatId, CancellationToken cancellationToken)
    {
        var group = await dbContext.Groups
            .SingleOrDefaultAsync(group => group.TelegramChatId == oldChatId, cancellationToken);

        if (group is not null)
        {
            group.MoveChat(newChatId);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}
