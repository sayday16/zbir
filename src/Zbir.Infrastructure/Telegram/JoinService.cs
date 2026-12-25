using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using Zbir.Domain.Groups;
using Zbir.Domain.Joining;
using Zbir.Domain.Outbox;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class JoinService(ZbirDbContext dbContext, BotSender sender, TimeProvider timeProvider)
{
    public const string PayloadPrefix = "join_";

    private const string ApprovePrefix = "approve:";
    private const string RejectPrefix = "reject:";
    private const string ConfirmNamePrefix = "name-yes:";
    private const string ChangeNamePrefix = "name-no:";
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

        if (request is { NameConfirmationId: not null })
        {
            await AskNameConfirmationAsync(request, cancellationToken);
            return;
        }

        await sender.TrySendAsync(userId, request?.FullName is null ? AskName : Waiting, cancellationToken);
    }

    public async Task<bool> TryAcceptNameAsync(long userId, string text, CancellationToken cancellationToken)
    {
        var request = await FindLatestRequestAsync(userId, cancellationToken);

        if (request is null)
        {
            return false;
        }

        if (request.IsSubmitted)
        {
            await sender.TrySendAsync(userId, Waiting, cancellationToken);
            return true;
        }

        if (!request.TrySetFullName(text))
        {
            await sender.TrySendAsync(userId, $"Потрібні повні ім'я та прізвище, без скорочень до однієї літери. {AskName}", cancellationToken);
            return true;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await AskNameConfirmationAsync(request, cancellationToken);

        return true;
    }

    public async Task<string?> FindNextStepAsync(long userId, CancellationToken cancellationToken) =>
        await FindLatestRequestAsync(userId, cancellationToken) switch
        {
            null => null,
            { FullName: null } => AskName,
            { IsSubmitted: false } => "Натисни кнопку під своїм ім'ям або напиши його ще раз.",
            _ => Waiting
        };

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
            .Where(request => groupIds.Contains(request.GroupId)
                && request.FullName != null
                && request.NameConfirmationId == null)
            .OrderBy(request => request.RequestedAt)
            .ToListAsync(cancellationToken);

        if (requests.Count == 0)
        {
            await sender.TrySendAsync(userId, "Нових заявок немає.", cancellationToken);
            return;
        }

        foreach (var request in requests)
        {
            var group = groups.Single(group => group.Id == request.GroupId);
            await sender.TrySendAsync(
                userId,
                await FormatRequestAsync(group, request, cancellationToken),
                cancellationToken,
                new InlineKeyboardMarkup(CreateDecisionButtons(request).Select(
                    button => InlineKeyboardButton.WithCallbackData(button.Text, button.Data))));
        }
    }

    public async Task DecideAsync(CallbackQuery query, CancellationToken cancellationToken)
    {
        var data = query.Data ?? string.Empty;
        var idStart = data.IndexOf(':') + 1;
        var prefix = data[..idStart];

        if (!Guid.TryParseExact(data[idStart..], "N", out var id))
        {
            prefix = string.Empty;
        }

        switch (prefix)
        {
            case ConfirmNamePrefix or ChangeNamePrefix:
                await DecideNameAsync(query, id, prefix == ConfirmNamePrefix, cancellationToken);
                break;
            case ApprovePrefix or RejectPrefix:
                await DecideRequestAsync(query, id, prefix == ApprovePrefix, cancellationToken);
                break;
            default:
                await sender.TryAnswerAsync(query, "Невідома кнопка.", cancellationToken);
                break;
        }
    }

    private async Task DecideNameAsync(
        CallbackQuery query,
        Guid confirmationId,
        bool isCorrect,
        CancellationToken cancellationToken)
    {
        var userId = query.From.Id;
        var request = await dbContext.JoinRequests.SingleOrDefaultAsync(
            request => request.NameConfirmationId == confirmationId && request.TelegramUserId == userId,
            cancellationToken);

        if (request is null)
        {
            await sender.TryAnswerAsync(query, "Ця кнопка вже не діє.", cancellationToken);
            return;
        }

        var name = request.FullName;

        if (isCorrect)
        {
            await SubmitAsync(request, cancellationToken);
        }
        else
        {
            request.ClearName();
            await dbContext.SaveChangesAsync(cancellationToken);
            await sender.TrySendAsync(userId, AskName, cancellationToken);
        }

        await sender.TryAnswerAsync(query, isCorrect ? "Прийнято" : "Напиши ще раз", cancellationToken);
        await sender.TryReplaceAsync(
            query,
            isCorrect ? $"Твоє ім'я: {name}" : $"Скасовано: {name}",
            cancellationToken);
    }

    private async Task SubmitAsync(JoinRequest request, CancellationToken cancellationToken)
    {
        request.ConfirmName();
        var group = await dbContext.Groups.SingleAsync(group => group.Id == request.GroupId, cancellationToken);

        if (group.OrganizerTelegramId == request.TelegramUserId)
        {
            await ApproveAsync(request, cancellationToken);
            return;
        }

        if (group.OrganizerTelegramId is { } organizerId)
        {
            dbContext.OutboxMessages.Add(OutboxMessage.Create(
                group.Id,
                OutboxKind.JoinRequest,
                organizerId,
                await FormatRequestAsync(group, request, cancellationToken),
                timeProvider.GetUtcNow(),
                buttons: CreateDecisionButtons(request)));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await sender.TrySendAsync(
            request.TelegramUserId,
            "Дякую! Передав організатору, він має підтвердити, що це ти.",
            cancellationToken);
    }

    private async Task DecideRequestAsync(
        CallbackQuery query,
        Guid requestId,
        bool isApproval,
        CancellationToken cancellationToken)
    {
        var request = await dbContext.JoinRequests
            .SingleOrDefaultAsync(request => request.Id == requestId, cancellationToken);

        if (request is not { IsSubmitted: true })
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
            QueueResult(request, "Організатор не підтвердив заявку. Якщо це помилка, натисни «Приєднатися» ще раз.");
            await dbContext.SaveChangesAsync(cancellationToken);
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
        QueueResult(request, "Готово, тебе додано до групи! Свій борг дивись командою /balance.");
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private void QueueResult(JoinRequest request, string text) =>
        dbContext.OutboxMessages.Add(OutboxMessage.Create(
            request.GroupId,
            OutboxKind.JoinResult,
            request.TelegramUserId,
            text,
            timeProvider.GetUtcNow()));

    private Task<JoinRequest?> FindLatestRequestAsync(long userId, CancellationToken cancellationToken) =>
        dbContext.JoinRequests
            .Where(request => request.TelegramUserId == userId)
            .OrderBy(request => request.FullName != null && request.NameConfirmationId == null)
            .ThenByDescending(request => request.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);

    private Task AskNameConfirmationAsync(JoinRequest request, CancellationToken cancellationToken) =>
        sender.TrySendAsync(
            request.TelegramUserId,
            $"Тебе звати {request.FullName}, правильно?",
            cancellationToken,
            new InlineKeyboardMarkup(
                InlineKeyboardButton.WithCallbackData(
                    "Так, правильно",
                    $"{ConfirmNamePrefix}{request.NameConfirmationId:N}"),
                InlineKeyboardButton.WithCallbackData(
                    "Ні, змінити",
                    $"{ChangeNamePrefix}{request.NameConfirmationId:N}")));

    private async Task<string> FormatRequestAsync(
        Group group,
        JoinRequest request,
        CancellationToken cancellationToken)
    {
        var existingMember = await FindMemberAsync(request, cancellationToken);
        var note = existingMember is null
            ? string.Empty
            : $"\nУ списку вже є {existingMember.DisplayName} без Telegram. Після «Так» це буде одна людина.";

        return $"{request.FullName} хоче приєднатися до «{group.Name}».{note}";
    }

    private static OutboxButton[] CreateDecisionButtons(JoinRequest request) =>
    [
        new("Так", $"{ApprovePrefix}{request.Id:N}"),
        new("Ні", $"{RejectPrefix}{request.Id:N}")
    ];

    private async Task<Member?> FindMemberAsync(JoinRequest request, CancellationToken cancellationToken) =>
        request.FindUnlinkedMember(await dbContext.Members
            .Where(member => member.GroupId == request.GroupId && member.TelegramUserId == null)
            .ToListAsync(cancellationToken));
}
