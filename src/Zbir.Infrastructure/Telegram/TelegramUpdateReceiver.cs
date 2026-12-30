using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Telegram.Bot.Types;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class TelegramUpdateReceiver(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<TelegramUpdateReceiver> logger)
{
    public static readonly TimeSpan RememberedFor = TimeSpan.FromDays(3);

    public async Task ReceiveAsync(Update update, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ZbirDbContext>();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        if (!await TryReserveAsync(dbContext, update.Id, cancellationToken))
        {
            logger.LogInformation("Update {UpdateId} is already handled", update.Id);
            return;
        }

        await HandleAsync(update, cancellationToken);
        await transaction.CommitAsync(CancellationToken.None);
    }

    private async Task<bool> TryReserveAsync(
        ZbirDbContext dbContext,
        int updateId,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var forgottenBefore = now - RememberedFor;
        var addedCount = await dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "HandledUpdates" ("Id", "HandledAt") VALUES ({updateId}, {now})
            ON CONFLICT ("Id") DO UPDATE SET "HandledAt" = EXCLUDED."HandledAt"
            WHERE "HandledUpdates"."HandledAt" < {forgottenBefore}
            """,
            cancellationToken);

        if (addedCount == 0)
        {
            return false;
        }

        await dbContext.HandledUpdates
            .Where(handled => handled.HandledAt < forgottenBefore)
            .ExecuteDeleteAsync(cancellationToken);

        return true;
    }

    private async Task HandleAsync(Update update, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<TelegramUpdateHandler>()
                .HandleAsync(update, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException
            && !DatabaseFailure.IsTemporary(exception))
        {
            logger.LogError(exception, "Update {UpdateId} is skipped", update.Id);
        }
    }
}
