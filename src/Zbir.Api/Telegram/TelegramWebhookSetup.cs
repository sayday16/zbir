using Zbir.Api.Jobs;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Api.Telegram;

internal sealed class TelegramWebhookSetup(
    BotSetup setup,
    Uri siteAddress,
    WebhookSecret secret,
    TimeProvider timeProvider,
    IHostApplicationLifetime lifetime,
    ILogger<TelegramWebhookSetup> logger) : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await lifetime.WaitUntilStartedAsync(stoppingToken);

        while (true)
        {
            try
            {
                await setup.UseWebhookAsync(siteAddress, secret, stoppingToken);
                return;
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError("The Telegram webhook is not set and will be set again: {Reason}", exception.Message);
            }

            await Task.Delay(RetryDelay, timeProvider, stoppingToken);
        }
    }
}
