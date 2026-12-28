namespace Zbir.Infrastructure.Monobank;

public sealed class MonobankWebhookCheck(MonobankClient client, MonobankWebhookListener listener)
{
    public async Task RunAsync(
        string jarId,
        Uri siteAddress,
        Action onStarted,
        Action<MonobankWebhookEvent> onReceived,
        CancellationToken cancellationToken)
    {
        await client.EnsureWebhookIsFreeAsync(jarId, cancellationToken);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var listening = ListenAsync(onReceived, stopping.Token);

        try
        {
            await client.SetWebhookAsync(new Uri(siteAddress, listener.Path), cancellationToken);
            onStarted();
            await listening;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            await client.RemoveWebhookAsync(CancellationToken.None);
            await stopping.CancelAsync();
            await listening.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task ListenAsync(Action<MonobankWebhookEvent> onReceived, CancellationToken cancellationToken)
    {
        await foreach (var received in listener.ListenAsync(cancellationToken))
        {
            onReceived(received);
        }
    }
}
