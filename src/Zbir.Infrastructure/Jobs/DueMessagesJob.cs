using Microsoft.EntityFrameworkCore;
using Zbir.Domain.Outbox;
using Zbir.Domain.Polls;
using Zbir.Infrastructure.Messaging;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Infrastructure.Jobs;

public sealed class DueMessagesJob(JobSteps steps, TimeProvider timeProvider) : IDueJob
{
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan ShortestDelay = TimeSpan.FromSeconds(5);

    public async Task<DateTimeOffset?> RunAsync(CancellationToken cancellationToken)
    {
        var isEveryPollSent = true;
        DateTimeOffset? nextAttemptAt = null;
        bool[] results =
        [
            await steps.TryAsync<PollService>(
                async polls => isEveryPollSent = await polls.SendDueAsync(cancellationToken),
                cancellationToken),
            await steps.TryAsync<MonthlyTopService>(top => top.QueueDueAsync(cancellationToken), cancellationToken),
            await steps.TryAsync<VotingMessageService>(
                voting => voting.QueueDueAsync(cancellationToken),
                cancellationToken),
            await DispatchAsync(cancellationToken),
            await steps.TryAsync<ReminderReportService>(
                reports => reports.CompleteRoundsAsync(cancellationToken),
                cancellationToken),
            await DispatchAsync(cancellationToken),
            await steps.TryAsync<ZbirDbContext>(
                async dbContext => nextAttemptAt = await FindNextAttemptAsync(dbContext, cancellationToken),
                cancellationToken)
        ];

        var now = timeProvider.GetUtcNow();
        var retryAt = isEveryPollSent && results.All(isDone => isDone) ? (DateTimeOffset?)null : now + RetryDelay;
        var nextRunAt = FindEarliest(nextAttemptAt, retryAt);

        return nextRunAt < now + ShortestDelay ? now + ShortestDelay : nextRunAt;
    }

    private Task<bool> DispatchAsync(CancellationToken cancellationToken) =>
        steps.TryAsync<OutboxDispatcher>(
            dispatcher => dispatcher.DispatchAsync(cancellationToken),
            cancellationToken);

    private static async Task<DateTimeOffset?> FindNextAttemptAsync(
        ZbirDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var waiting = await dbContext.OutboxMessages
            .Where(message => message.Status == OutboxStatus.Waiting)
            .MinAsync(message => (DateTimeOffset?)message.NextAttemptAt, cancellationToken);
        var sending = await dbContext.OutboxMessages
            .Where(message => message.Status == OutboxStatus.Sending)
            .MinAsync(message => message.LastAttemptAt, cancellationToken);
        var poll = await dbContext.GamePolls
            .Where(poll => poll.Status == GamePollStatus.Sending)
            .MinAsync(poll => (DateTimeOffset?)poll.StartedAt, cancellationToken);

        return FindEarliest(waiting, sending + OutboxMessage.SendingTimeout, poll + GamePoll.SendingTimeout);
    }

    private static DateTimeOffset? FindEarliest(params DateTimeOffset?[] times) => times.Min();
}
