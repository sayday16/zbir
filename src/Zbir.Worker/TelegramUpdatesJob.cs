using Zbir.Infrastructure.Telegram;

namespace Zbir.Worker;

public sealed class TelegramUpdatesJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IConfiguration configuration,
    JobHeartbeat heartbeat,
    ILogger<TelegramUpdatesJob> logger)
    : RepeatingJob(scopeFactory, timeProvider, heartbeat, logger, RetryDelay)
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    protected override async Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var reader = services.GetRequiredService<TelegramUpdateReader>();
        await services.GetRequiredService<BotSetup>()
            .UseLongPollingAsync(configuration["MiniApp:Url"], cancellationToken);

        while (true)
        {
            await reader.ReadAsync(cancellationToken);
            Beat();
        }
    }
}
