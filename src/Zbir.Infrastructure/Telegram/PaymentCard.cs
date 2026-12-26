using System.Globalization;
using Telegram.Bot.Types.ReplyMarkups;
using Zbir.Domain;
using Zbir.Domain.Groups;
using Zbir.Domain.Ledger;
using Zbir.Domain.Outbox;
using Zbir.Infrastructure.Payments;

namespace Zbir.Infrastructure.Telegram;

internal sealed record PaymentCard(string Text, IReadOnlyList<OutboxButton> Buttons)
{
    private static readonly StringComparer NameOrder =
        StringComparer.Create(CultureInfo.GetCultureInfo("uk-UA"), ignoreCase: true);

    public static PaymentCard Create(PaymentReview review) =>
        review.IsPending
            ? CreateChoice(review)
            : new PaymentCard(
                $"{Describe(review)}\n\n{DescribeResult(review)}",
                [CreateButton(review, "Змінити", PaymentAction.Change)]);

    public static PaymentCard CreateChoice(PaymentReview review)
    {
        var question = review.IsPending
            ? "За кого ця оплата?"
            : $"Зараз: {DescribeResult(review)}\nЗа кого ця оплата насправді?";
        var buttons = review.SuggestedMembers
            .Select(member => CreateButton(review, member.DisplayName, PaymentAction.ChooseMember, member))
            .Append(CreateButton(review, "Інший учасник", PaymentAction.ListMembers))
            .Append(CreateButton(review, "Не за футзал", PaymentAction.Ignore));

        return new PaymentCard(
            $"{Describe(review)}\n\n{question}",
            review.IsPending ? [.. buttons] : [.. buttons, CreateBackButton(review)]);
    }

    public static PaymentCard CreateMemberList(PaymentReview review) => new(
        $"{Describe(review)}\n\nОбери учасника:",
        [
            .. review.Members
                .OrderBy(member => member.DisplayName, NameOrder)
                .Select(member => CreateButton(review, member.DisplayName, PaymentAction.ChooseMember, member)),
            CreateBackButton(review)
        ]);

    public static PaymentCard CreateRememberQuestion(PaymentReview review, Member member) => new(
        $"{Describe(review)}\n\nЗарахувати на {member.DisplayName}.\n"
        + "Запам'ятати цей підпис, щоб наступні такі платежі зараховувалися самі?",
        [
            CreateButton(review, "Запам'ятати", PaymentAction.AssignAlways, member),
            CreateButton(review, "Лише цей раз", PaymentAction.AssignOnce, member),
            CreateBackButton(review)
        ]);

    public static InlineKeyboardMarkup CreateMarkup(IEnumerable<OutboxButton> buttons) => new(
        buttons.Select(button => new[] { InlineKeyboardButton.WithCallbackData(button.Text, button.Data) }));

    private static OutboxButton CreateBackButton(PaymentReview review) =>
        CreateButton(review, "Назад", PaymentAction.ShowCard);

    private static OutboxButton CreateButton(
        PaymentReview review,
        string text,
        PaymentAction action,
        Member? member = null) =>
        new(text, new PaymentButton(action, review.Transaction.Id, review.Version, member?.Id).Encode());

    private static string Describe(PaymentReview review)
    {
        var transaction = review.Transaction;
        var time = KyivTime.ToLocal(transaction.OccurredAt)
            .ToString("dd.MM.yyyy 'о' HH:mm", CultureInfo.InvariantCulture);

        return $"«{review.Group.Name}»: платіж {MoneyText.Format(transaction.AmountKopecks)}, {time}\n"
            + $"Підпис: {FormatOptional(transaction.Description)}\n"
            + $"Коментар: {FormatOptional(transaction.Comment)}";
    }

    private static string DescribeResult(PaymentReview review)
    {
        var names = review.Members.ToDictionary(member => member.Id, member => member.DisplayName);
        var credits = LedgerHistory.GetActive(review.History)
            .Select(entry => $"{names[entry.MemberId]}, {MoneyText.Format(entry.AmountKopecks)}")
            .ToArray();
        var note = review.IsPayerRemembered ? "\nПідпис запам'ятовано." : string.Empty;

        return credits.Length == 0
            ? "Не за футзал, нікому не зараховано."
            : $"Зараховано: {string.Join("; ", credits)}.{note}";
    }

    private static string FormatOptional(string? text) => string.IsNullOrWhiteSpace(text) ? "немає" : text.Trim();
}
