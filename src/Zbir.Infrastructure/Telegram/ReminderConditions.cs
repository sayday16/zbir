using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zbir.Domain.Groups;
using Zbir.Domain.Outbox;
using Zbir.Domain.Payments;
using Zbir.Domain.Reminders;
using Zbir.Infrastructure.Payments;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure.Telegram;

public sealed class ReminderConditions(
    ZbirDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<ReminderConditions> logger,
    StatementImporter? importer = null)
{
    private static readonly TimeSpan FreshPeriod = TimeSpan.FromMinutes(2);

    public async Task<bool> EnsureFreshPaymentsAsync(Guid groupId, CancellationToken cancellationToken)
    {
        var jar = await dbContext.JarConnections.AsNoTracking()
            .SingleOrDefaultAsync(jar => jar.GroupId == groupId, cancellationToken);

        return jar is null
            || jar.LastImportedAt >= timeProvider.GetUtcNow() - FreshPeriod
            || await TryImportAsync(groupId, cancellationToken);
    }

    public async Task<bool> HasUnreviewedPaymentsAsync(
        Group group,
        ReminderRound round,
        CancellationToken cancellationToken)
    {
        var waitingCount = await dbContext.BankTransactions.CountAsync(
            transaction => transaction.GroupId == group.Id && transaction.Status == BankTransactionStatus.Pending,
            cancellationToken);

        if (waitingCount == 0)
        {
            return false;
        }

        logger.LogInformation("Reminders are postponed: {Count} payments are waiting", waitingCount);

        if (round.OrganizerAskedAt is null)
        {
            var now = timeProvider.GetUtcNow();
            round.AskOrganizer(now);

            if (group.OrganizerTelegramId is { } organizerId)
            {
                dbContext.OutboxMessages.Add(OutboxMessage.Create(
                    group.Id,
                    OutboxKind.ReviewRequest,
                    organizerId,
                    ReminderText.FormatReviewRequest(group, waitingCount),
                    now,
                    ReminderSchedule.GetEnd(round.Date)));
            }
        }

        return true;
    }

    private async Task<bool> TryImportAsync(Guid groupId, CancellationToken cancellationToken)
    {
        if (importer is null)
        {
            logger.LogWarning("Reminders are postponed: payment import is off");
            return false;
        }

        try
        {
            await importer.ImportAsync(groupId, cancellationToken);

            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                "Reminders are postponed: payments are not imported: {ErrorType}: {Reason}",
                exception.GetType().Name,
                exception.Message);

            return false;
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }
    }
}
