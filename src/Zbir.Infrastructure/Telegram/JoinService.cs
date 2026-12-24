using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using Zbir.Domain.Groups;
using Zbir.Domain.Joining;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class JoinService(ZbirDbContext dbContext, BotSender sender, TimeProvider timeProvider)
{
    public const string PayloadPrefix = "join_";

    private const string ApprovePrefix = "approve:";
    private const string RejectPrefix = "reject:";
    private const string AskName = "Напиши своє ім'я та прізвище так, як у банку. Наприклад: Андрій Тестовий.";
    private const string Waiting = "Заявка вже чекає на організатора. Я напишу, коли він відповість.";

    public async Task StartAsync(long userId, string payload, CancellationToken cancellationToken)
    {
        if (!payload.StartsWith(PayloadPrefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(payload[PayloadPrefix.Length..], "N", out var groupId)
            || !await dbContext.Groups.AnyAsync(
                group => group.Id == groupId && group.TelegramChatId != null,
                cancellationToken))
        {
            await sender.TrySendAsync(
                userId,
                "Щоб приєднатися, натисни кнопку «Приєднатися» у своїй групі.",
                cancellationToken);
            return;
        }

        if (await dbContext.Members.AnyAsync(
            member => member.GroupId == groupId && member.TelegramUserId == userId,
            cancellationToken))
        {
            await sender.TrySendAsync(userId, "Ти вже в групі. Свій борг дивись командою /balance.", cancellationToken);
            return;
        }

        var request = await dbContext.JoinRequests.SingleOrDefaultAsync(
            request => request.GroupId == groupId && request.TelegramUserId == userId,
            cancellationToken);

        if (request is null)
        {
            dbContext.JoinRequests.Add(JoinRequest.Create(groupId, userId, timeProvider.GetUtcNow()));
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await sender.TrySendAsync(userId, request?.FullName is null ? AskName : Waiting, cancellationToken);
    }

    public async Task<bool> TryAcceptNameAsync(long userId, string text, CancellationToken cancellationToken)
    {
        var request = await dbContext.JoinRequests
            .Where(request => request.TelegramUserId == userId)
            .OrderBy(request => request.FullName != null)
            .ThenByDescending(request => request.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (request is null)
        {
            return false;
        }

        if (request.FullName is not null)
        {
            await sender.TrySendAsync(userId, Waiting, cancellationToken);
            return true;
        }

        if (!request.TrySetFullName(text))
        {
            await sender.TrySendAsync(userId, $"Потрібні повні ім'я та прізвище, без скорочень до однієї літери. {AskName}", cancellationToken);
            return true;
        }

        var group = await dbContext.Groups.SingleAsync(group => group.Id == request.GroupId, cancellationToken);

        if (group.OrganizerTelegramId == userId)
        {
            await ApproveAsync(request, cancellationToken);
            return true;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await sender.TrySendAsync(
            userId,
            "Дякую! Передав організатору, він має підтвердити, що це ти.",
            cancellationToken);
        await SendToOrganizerAsync(group, request, cancellationToken);

        return true;
    }

    public async Task ShowRequestsAsync(long userId, CancellationToken cancellationToken)
    {
        var groups = await dbContext.Groups
            .Where(group => group.OrganizerTelegramId == userId)
            .ToListAsync(cancellationToken);

        if (groups.Count == 0)
        {
            await sender.TrySendAsync(userId, "Ця команда лише для організатора.", cancellationToken);
            return;
        }

        var groupIds = groups.Select(group => group.Id).ToArray();
        var requests = await dbContext.JoinRequests
            .Where(request => groupIds.Contains(request.GroupId) && request.FullName != null)
            .OrderBy(request => request.RequestedAt)
            .ToListAsync(cancellationToken);

        if (requests.Count == 0)
        {
            await sender.TrySendAsync(userId, "Нових заявок немає.", cancellationToken);
            return;
        }

        foreach (var request in requests)
        {
            await SendToOrganizerAsync(
                groups.Single(group => group.Id == request.GroupId),
                request,
                cancellationToken);
        }
    }

    public async Task DecideAsync(CallbackQuery query, CancellationToken cancellationToken)
    {
        var data = query.Data ?? string.Empty;
        var isApproval = data.StartsWith(ApprovePrefix, StringComparison.Ordinal);

        if (!isApproval && !data.StartsWith(RejectPrefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(data[(data.IndexOf(':') + 1)..], "N", out var requestId))
        {
            await sender.TryAnswerAsync(query, "Невідома кнопка.", cancellationToken);
            return;
        }

        var request = await dbContext.JoinRequests
            .SingleOrDefaultAsync(request => request.Id == requestId, cancellationToken);

        if (request?.FullName is null)
        {
            await sender.TryAnswerAsync(query, "Цю заявку вже розглянуто.", cancellationToken);
            return;
        }

        if (!await dbContext.Groups.AnyAsync(
            group => group.Id == request.GroupId && group.OrganizerTelegramId == query.From.Id,
            cancellationToken))
        {
            await sender.TryAnswerAsync(query, "Відповідає лише організатор.", cancellationToken);
            return;
        }

        if (isApproval)
        {
            await ApproveAsync(request, cancellationToken);
        }
        else
        {
            dbContext.JoinRequests.Remove(request);
            await dbContext.SaveChangesAsync(cancellationToken);
            await sender.TrySendAsync(
                request.TelegramUserId,
                "Організатор не підтвердив заявку. Якщо це помилка, натисни «Приєднатися» ще раз.",
                cancellationToken);
        }

        var result = isApproval ? "Додано" : "Відхилено";
        await sender.TryAnswerAsync(query, result, cancellationToken);
        await sender.TryReplaceAsync(query, $"{result}: {request.FullName}", cancellationToken);
    }

    private async Task ApproveAsync(JoinRequest request, CancellationToken cancellationToken)
    {
        var existingMember = await FindMemberAsync(request, cancellationToken);
        var member = request.Approve(existingMember, timeProvider.GetUtcNow());

        if (existingMember is null)
        {
            dbContext.Members.Add(member);
        }

        dbContext.JoinRequests.Remove(request);
        await dbContext.SaveChangesAsync(cancellationToken);
        await sender.TrySendAsync(
            request.TelegramUserId,
            "Готово, тебе додано до групи! Свій борг дивись командою /balance.",
            cancellationToken);
    }

    private async Task SendToOrganizerAsync(Group group, JoinRequest request, CancellationToken cancellationToken)
    {
        if (group.OrganizerTelegramId is not { } organizerId)
        {
            return;
        }

        var existingMember = await FindMemberAsync(request, cancellationToken);
        var note = existingMember is null
            ? string.Empty
            : $"\nУ списку вже є {existingMember.DisplayName} без Telegram. Після «Так» це буде одна людина.";

        await sender.TrySendAsync(
            organizerId,
            $"{request.FullName} хоче приєднатися до «{group.Name}».{note}",
            cancellationToken,
            new InlineKeyboardMarkup(
                InlineKeyboardButton.WithCallbackData("Так", $"{ApprovePrefix}{request.Id:N}"),
                InlineKeyboardButton.WithCallbackData("Ні", $"{RejectPrefix}{request.Id:N}")));
    }

    private async Task<Member?> FindMemberAsync(JoinRequest request, CancellationToken cancellationToken) =>
        request.FindUnlinkedMember(await dbContext.Members
            .Where(member => member.GroupId == request.GroupId && member.TelegramUserId == null)
            .ToListAsync(cancellationToken));
}
