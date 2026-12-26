using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Types;
using Zbir.Domain.Payments;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class PaymentReviewService(ZbirDbContext dbContext, PaymentService payments, BotSender sender)
{
    private const int CardLimit = 10;

    public async Task ShowWaitingAsync(long userId, CancellationToken cancellationToken)
    {
        var groupIds = await dbContext.Groups
            .Where(group => group.OrganizerTelegramId == userId)
            .Select(group => group.Id)
            .ToListAsync(cancellationToken);

        if (groupIds.Count == 0)
        {
            await sender.TrySendAsync(userId, "Ця команда лише для організатора.", cancellationToken);
            return;
        }

        var waitingIds = await dbContext.BankTransactions
            .Where(transaction => groupIds.Contains(transaction.GroupId)
                && transaction.Status == BankTransactionStatus.Pending)
            .OrderBy(transaction => transaction.OccurredAt)
            .Select(transaction => transaction.Id)
            .ToListAsync(cancellationToken);

        if (waitingIds.Count == 0)
        {
            await sender.TrySendAsync(userId, "Нерозібраних платежів немає.", cancellationToken);
            return;
        }

        foreach (var id in waitingIds.Take(CardLimit))
        {
            if (await payments.FindReviewAsync(id, cancellationToken) is { } review)
            {
                var card = PaymentCard.Create(review);
                await sender.TrySendAsync(
                    userId,
                    card.Text,
                    cancellationToken,
                    PaymentCard.CreateMarkup(card.Buttons));
            }
        }

        if (waitingIds.Count > CardLimit)
        {
            await sender.TrySendAsync(
                userId,
                $"Ще платежів: {waitingIds.Count - CardLimit}. Розбери ці й напиши /payments ще раз.",
                cancellationToken);
        }
    }

    public async Task DecideAsync(CallbackQuery query, CancellationToken cancellationToken)
    {
        if (PaymentButton.Parse(query.Data) is not { } button
            || await payments.FindReviewAsync(button.TransactionId, cancellationToken) is not { } review)
        {
            await sender.TryAnswerAsync(query, "Ця кнопка вже не діє.", cancellationToken);
            return;
        }

        if (review.Group.OrganizerTelegramId != query.From.Id)
        {
            await sender.TryAnswerAsync(query, "Відповідає лише організатор.", cancellationToken);
            return;
        }

        var (answer, card) = button.Action switch
        {
            PaymentAction.ShowCard => (string.Empty, PaymentCard.Create(review)),
            PaymentAction.Change => (string.Empty, PaymentCard.CreateChoice(review)),
            _ when button.Version != review.Version => ShowCurrent(review),
            PaymentAction.ListMembers => (string.Empty, PaymentCard.CreateMemberList(review)),
            PaymentAction.Ignore => await IgnoreAsync(button, cancellationToken),
            _ => await ChooseMemberAsync(button, review, cancellationToken)
        };

        await sender.TryAnswerAsync(query, answer, cancellationToken);
        await sender.TryReplaceAsync(
            query,
            card.Text,
            cancellationToken,
            PaymentCard.CreateMarkup(card.Buttons));
    }

    private static (string Answer, PaymentCard Card) ShowCurrent(PaymentReview review) =>
        ("Цей платіж уже розібрано.", PaymentCard.Create(review));

    private async Task<(string Answer, PaymentCard Card)> ChooseMemberAsync(
        PaymentButton button,
        PaymentReview review,
        CancellationToken cancellationToken)
    {
        if (review.Members.SingleOrDefault(member => member.Id == button.MemberId) is not { } member)
        {
            return ("Цього учасника немає в групі.", PaymentCard.CreateChoice(review));
        }

        if (button.Action == PaymentAction.ChooseMember && review.CanRememberPayer)
        {
            return (string.Empty, PaymentCard.CreateRememberQuestion(review, member));
        }

        var isAssigned = await payments.TryAssignAsync(
            button.TransactionId,
            [new RequestedShare(member.Id)],
            remembersPayer: button.Action == PaymentAction.AssignAlways,
            button.Version,
            cancellationToken);

        return await ShowResultAsync(button.TransactionId, isAssigned, "Зараховано", cancellationToken);
    }

    private async Task<(string Answer, PaymentCard Card)> IgnoreAsync(
        PaymentButton button,
        CancellationToken cancellationToken)
    {
        var isIgnored = await payments.TryIgnoreAsync(button.TransactionId, button.Version, cancellationToken);

        return await ShowResultAsync(button.TransactionId, isIgnored, "Не зараховано", cancellationToken);
    }

    private async Task<(string Answer, PaymentCard Card)> ShowResultAsync(
        Guid transactionId,
        bool isDone,
        string answer,
        CancellationToken cancellationToken)
    {
        var review = await payments.FindReviewAsync(transactionId, cancellationToken)
            ?? throw new PaymentException("Bank transaction is not found.");

        return isDone ? (answer, PaymentCard.Create(review)) : ShowCurrent(review);
    }
}
