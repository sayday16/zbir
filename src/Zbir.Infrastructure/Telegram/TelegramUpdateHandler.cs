using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Zbir.Infrastructure.Telegram;

public sealed class TelegramUpdateHandler(
    BotProfile profile,
    BotSender sender,
    GroupChatService groupChats,
    JoinService joining,
    PollService polls,
    BalanceService balances)
{
    private const string Help =
        "Я веду збори на футзал.\n/balance - мій борг\n/requests - заявки гравців (для організатора)";

    public async Task HandleAsync(Update update, CancellationToken cancellationToken)
    {
        switch (update)
        {
            case { PollAnswer: { } answer }:
                await polls.RecordVoteAsync(answer, cancellationToken);
                break;
            case { CallbackQuery: { } query }:
                await joining.DecideAsync(query, cancellationToken);
                break;
            case { Message: { MigrateToChatId: { } newChatId } message }:
                await groupChats.MoveAsync(message.Chat.Id, newChatId, cancellationToken);
                break;
            case { Message: { Text: { } text } message }:
                await HandleTextAsync(message, text, cancellationToken);
                break;
        }
    }

    private async Task HandleTextAsync(Message message, string text, CancellationToken cancellationToken)
    {
        var command = BotCommandText.Parse(text, await profile.GetUsernameAsync(cancellationToken));

        if (command?.Name == "connect")
        {
            await groupChats.ConnectAsync(message, command.Argument, cancellationToken);
        }
        else if (command?.Name == "poll")
        {
            await polls.SendByOrganizerAsync(message, cancellationToken);
        }
        else if (message is { Chat.Type: ChatType.Private, From: { } user })
        {
            await HandlePrivateAsync(user.Id, text, command, cancellationToken);
        }
    }

    private async Task HandlePrivateAsync(
        long userId,
        string text,
        BotCommandText? command,
        CancellationToken cancellationToken)
    {
        switch (command?.Name)
        {
            case "start" when command.Argument.Length > 0:
                await joining.StartAsync(userId, command.Argument, cancellationToken);
                break;
            case "balance":
                await balances.ShowAsync(userId, cancellationToken);
                break;
            case "requests":
                await joining.ShowRequestsAsync(userId, cancellationToken);
                break;
            case null when await joining.TryAcceptNameAsync(userId, text, cancellationToken):
                break;
            default:
                await sender.TrySendAsync(userId, Help, cancellationToken);
                break;
        }
    }
}
