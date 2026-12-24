using Microsoft.EntityFrameworkCore;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Games;

public sealed class ChatSummaryService(ZbirDbContext dbContext, ChatPeopleCounter people)
{
    public async Task<ChatSummary> GetAsync(
        long telegramUserId,
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var group = await dbContext.Groups.AsNoTracking()
            .SingleOrDefaultAsync(
                group => group.Id == groupId && dbContext.Members.Any(
                    member => member.GroupId == groupId && member.TelegramUserId == telegramUserId),
                cancellationToken)
            ?? throw new GameException(GameErrorKind.NotFound, GameErrors.NotFound);

        if (group.OrganizerTelegramId != telegramUserId)
        {
            throw new GameException(GameErrorKind.Forbidden, GameErrors.OrganizerOnly);
        }

        var joinedCount = await dbContext.Members.CountAsync(
            member => member.GroupId == groupId && member.TelegramUserId != null,
            cancellationToken);

        return new ChatSummary(
            group.TelegramChatId is { } chatId ? await people.FindCountAsync(chatId, cancellationToken) : null,
            joinedCount);
    }
}
