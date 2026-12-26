using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace Zbir.Infrastructure.Telegram;

public sealed class BotSender(ITelegramBotClient bot, BotProfile profile, ILogger<BotSender> logger)
{
    public Task<bool> TrySendAsync(
        long chatId,
        string text,
        CancellationToken cancellationToken,
        InlineKeyboardMarkup? buttons = null) =>
        TryAsync(() => bot.SendMessage(chatId, text, replyMarkup: buttons, cancellationToken: cancellationToken));

    public Task<bool> TryAnswerAsync(CallbackQuery query, string text, CancellationToken cancellationToken) =>
        TryAsync(() => bot.AnswerCallbackQuery(query.Id, text, cancellationToken: cancellationToken));

    public Task<bool> TryReplaceAsync(
        CallbackQuery query,
        string text,
        CancellationToken cancellationToken,
        InlineKeyboardMarkup? buttons = null) =>
        query.Message is { } message
            ? TryAsync(() => bot.EditMessageText(
                message.Chat.Id,
                message.Id,
                text,
                replyMarkup: buttons,
                cancellationToken: cancellationToken))
            : Task.FromResult(false);

    public async Task<InlineKeyboardMarkup> CreateJoinButtonAsync(Guid groupId, CancellationToken cancellationToken)
    {
        var username = await profile.GetUsernameAsync(cancellationToken);

        return new InlineKeyboardMarkup(InlineKeyboardButton.WithUrl(
            "Приєднатися",
            $"https://t.me/{username}?start={JoinService.PayloadPrefix}{groupId:N}"));
    }

    private async Task<bool> TryAsync(Func<Task> send)
    {
        try
        {
            await send();

            return true;
        }
        catch (RequestException exception)
        {
            logger.LogWarning("Telegram did not accept a message: {Reason}", exception.Message);

            return false;
        }
    }
}
